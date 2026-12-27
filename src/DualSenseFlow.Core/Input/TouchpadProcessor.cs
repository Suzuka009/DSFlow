using DualSenseFlow.Core.Hid;
using DualSenseFlow.Core.Models;

namespace DualSenseFlow.Core.Input;

public readonly record struct MouseActionDelta(
    int MoveX,
    int MoveY,
    int ScrollVertical,
    int ScrollHorizontal,
    bool LeftDown,
    bool LeftUp,
    bool RightDown,
    bool RightUp,
    bool TapLeftClick,
    bool TapRightClick)
{
    public bool HasAction =>
        MoveX != 0 || MoveY != 0 ||
        ScrollVertical != 0 || ScrollHorizontal != 0 ||
        LeftDown || LeftUp || RightDown || RightUp ||
        TapLeftClick || TapRightClick;
}

/// <summary>
/// Stateful gesture & cursor engine converting DualSense capacitive touchpad reports (1920x1080)
/// into smooth Windows mouse deltas, single-finger tap/click, two-finger right-click, and two-finger scroll.
/// </summary>
public sealed class TouchpadProcessor
{
    private const double TapMaxDurationMs = 210.0;
    private const double TapMaxTravelPx = 42.0;

    private bool _prevTouch0;
    private bool _prevTouch1;
    private byte _prevTouch0Id;
    private byte _prevTouch1Id;
    private ushort _prevX0;
    private ushort _prevY0;
    private ushort _prevMidX;
    private ushort _prevMidY;

    private bool _prevClick;
    private bool _activePhysicalRightClick;

    // Sub-pixel & scroll accumulators so gentle slow glides stay silky smooth
    private double _accumMoveX;
    private double _accumMoveY;
    private double _accumScrollY;
    private double _accumScrollX;

    // Tap tracking
    private bool _tapCandidate;
    private bool _tapHadTwoFingers;
    private long _tapStartMs;
    private double _tapTravelPx;
    private ushort _tapStartX0;
    private ushort _tapStartY0;

    /// <summary>Button releases owed to Windows if a click is still held, then a full state reset.</summary>
    public MouseActionDelta ReleaseAndReset()
    {
        bool left = _prevClick && !_activePhysicalRightClick;
        bool right = _prevClick && _activePhysicalRightClick;
        Reset();
        return new MouseActionDelta(0, 0, 0, 0, false, left, false, right, false, false);
    }

    public void Reset()
    {
        _prevTouch0 = false;
        _prevTouch1 = false;
        _prevClick = false;
        _activePhysicalRightClick = false;
        _accumMoveX = 0;
        _accumMoveY = 0;
        _accumScrollY = 0;
        _accumScrollX = 0;
        _tapCandidate = false;
        _tapHadTwoFingers = false;
    }

    public MouseActionDelta Process(in DualSenseInputState input, TouchpadSettings settings, long nowMs)
    {
        if (!settings.EnableTouchpadMouse || !input.IsFullReport)
        {
            // Release any held click cleanly if disabled while pressed
            bool relLeft = false;
            bool relRight = false;
            if (_prevClick)
            {
                if (_activePhysicalRightClick) relRight = true;
                else relLeft = true;
                _prevClick = false;
                _activePhysicalRightClick = false;
            }
            _prevTouch0 = false;
            _prevTouch1 = false;
            return new MouseActionDelta(0, 0, 0, 0, false, relLeft, false, relRight, false, false);
        }

        int moveX = 0;
        int moveY = 0;
        int scrollV = 0;
        int scrollH = 0;
        bool leftDown = false, leftUp = false, rightDown = false, rightUp = false;
        bool tapLeft = false, tapRight = false;

        var t0 = input.Touch0;
        var t1 = input.Touch1;
        bool active0 = t0.IsActive;
        bool active1 = t1.IsActive;

        // 1. Physical touchpad click (press-down / release)
        bool click = input.TouchpadClick;
        if (click && !_prevClick)
        {
            bool useRight = (active0 && active1) ||
                            (settings.RightSideClickRightButton && active0 && t0.X >= DualSenseConstants.TouchpadMaxX * 0.62);
            _activePhysicalRightClick = useRight;
            if (useRight) rightDown = true;
            else leftDown = true;
            _tapCandidate = false; // Physical press cancels tap gesture
        }
        else if (!click && _prevClick)
        {
            if (_activePhysicalRightClick) rightUp = true;
            else leftUp = true;
            _activePhysicalRightClick = false;
        }
        _prevClick = click;

        // 2. Tap detection lifecycle
        bool anyActive = active0 || active1;
        bool prevAny = _prevTouch0 || _prevTouch1;

        if (anyActive && !prevAny && !click)
        {
            _tapCandidate = true;
            _tapHadTwoFingers = active0 && active1;
            _tapStartMs = nowMs;
            _tapTravelPx = 0;
            _tapStartX0 = active0 ? t0.X : t1.X;
            _tapStartY0 = active0 ? t0.Y : t1.Y;
        }
        else if (anyActive && _tapCandidate)
        {
            if (active0 && active1)
            {
                _tapHadTwoFingers = true;
            }
            if (active0)
            {
                double dx = t0.X - _tapStartX0;
                double dy = t0.Y - _tapStartY0;
                _tapTravelPx = Math.Max(_tapTravelPx, Math.Sqrt(dx * dx + dy * dy));
            }
            if (_tapTravelPx > TapMaxTravelPx || (nowMs - _tapStartMs) > TapMaxDurationMs)
            {
                _tapCandidate = false;
            }
        }
        else if (!anyActive && prevAny)
        {
            if (_tapCandidate && (nowMs - _tapStartMs) <= TapMaxDurationMs && _tapTravelPx <= TapMaxTravelPx)
            {
                if (_tapHadTwoFingers && settings.TwoFingerTapRightClick)
                    tapRight = true;
                else if (!_tapHadTwoFingers && settings.TapToClick)
                    tapLeft = true;
            }
            _tapCandidate = false;
            _tapHadTwoFingers = false;
            _accumMoveX = 0;
            _accumMoveY = 0;
            _accumScrollX = 0;
            _accumScrollY = 0;
        }

        // 3. Two-finger scroll
        if (active0 && active1)
        {
            ushort midX = (ushort)((t0.X + t1.X) / 2);
            ushort midY = (ushort)((t0.Y + t1.Y) / 2);

            if (_prevTouch0 && _prevTouch1 && _prevTouch0Id == t0.TrackingId && _prevTouch1Id == t1.TrackingId && settings.TwoFingerScroll)
            {
                int dx = midX - _prevMidX;
                int dy = midY - _prevMidY;

                // Ignore spurious wrap jumps
                if (Math.Abs(dx) < 300 && Math.Abs(dy) < 300)
                {
                    double dir = settings.InvertScroll ? 1.0 : -1.0;
                    _accumScrollY += dy * settings.ScrollSensitivity * 0.65 * dir;
                    _accumScrollX += dx * settings.ScrollSensitivity * 0.55;

                    int stepV = (int)Math.Truncate(_accumScrollY);
                    if (Math.Abs(stepV) >= 12)
                    {
                        scrollV = stepV;
                        _accumScrollY -= stepV;
                    }

                    int stepH = (int)Math.Truncate(_accumScrollX);
                    if (Math.Abs(stepH) >= 16)
                    {
                        scrollH = stepH;
                        _accumScrollX -= stepH;
                    }
                }
            }

            _prevMidX = midX;
            _prevMidY = midY;
        }
        // 4. Single-finger cursor glide
        else if (active0 && !active1 && _prevTouch0 && !_prevTouch1 && _prevTouch0Id == t0.TrackingId)
        {
            int dx = t0.X - _prevX0;
            int dy = t0.Y - _prevY0;

            if (Math.Abs(dx) < 350 && Math.Abs(dy) < 350)
            {
                double sens = Math.Clamp(settings.Sensitivity, 0.1, 5.0) * 0.85;
                _accumMoveX += dx * sens;
                _accumMoveY += dy * sens;

                moveX = (int)Math.Truncate(_accumMoveX);
                moveY = (int)Math.Truncate(_accumMoveY);
                _accumMoveX -= moveX;
                _accumMoveY -= moveY;
            }
        }

        _prevTouch0 = active0;
        _prevTouch1 = active1;
        _prevTouch0Id = t0.TrackingId;
        _prevTouch1Id = t1.TrackingId;
        _prevX0 = t0.X;
        _prevY0 = t0.Y;

        return new MouseActionDelta(
            moveX, moveY, scrollV, scrollH,
            leftDown, leftUp, rightDown, rightUp,
            tapLeft, tapRight);
    }
}
