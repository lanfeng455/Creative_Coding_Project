#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
using UnityEngine;

public partial class RightHandIndexRayProvider
{
    // Per hand: tip, PIP, thumb, wrist and middle MCP in normalized camera coordinates.
    [DllImport("__Internal")]
    private static extern int WordDefenseReadHands([Out] float[] points);

    private readonly float[] browserPoints = new float[20];

    private Vector2 BrowserPoint(int index) => new Vector2(
        (1f - browserPoints[index]) * Screen.width,
        (1f - browserPoints[index + 1]) * Screen.height);

    private void LateUpdate()
    {
        int count = WordDefenseReadHands(browserPoints);
        HasOneTip = count == 1;
        HasTwoTips = count == 2;
        if (count == 0)
        {
            _tipSmInit = _tipSmSInit = pinched = false;
            pinchFrame = -10;
            return;
        }

        Vector2 first = BrowserPoint(0);
        if (HasTwoTips)
        {
            int left = first.x <= BrowserPoint(10).x ? 0 : 10;
            int right = 10 - left;
            float blend = _tipSmInit ? smoothingAlpha : 1f;
            TipScreenA = Vector2.Lerp(TipScreenA, BrowserPoint(left), blend);
            TipScreenB = Vector2.Lerp(TipScreenB, BrowserPoint(right), blend);
            PipScreenA = Vector2.Lerp(PipScreenA, BrowserPoint(left + 2), blend);
            PipScreenB = Vector2.Lerp(PipScreenB, BrowserPoint(right + 2), blend);
        }
        else
        {
            float blend = _tipSmSInit ? smoothingAlpha : 1f;
            TipScreenSingle = Vector2.Lerp(TipScreenSingle, first, blend);
            PipScreenSingle = Vector2.Lerp(PipScreenSingle, BrowserPoint(2), blend);
        }
        _tipSmInit = HasTwoTips;
        _tipSmSInit = HasOneTip;

        if (!TrackPorchPinch) return;
        // Keep the hand nearest the last porch position if detector order changes.
        int hand = HasTwoTips && Time.frameCount - pinchFrame <= 1 &&
            (BrowserPoint(10) - pinchTip).sqrMagnitude < (first - pinchTip).sqrMagnitude ? 10 : 0;
        Vector2 tip = BrowserPoint(hand);
        float palm = Vector2.Distance(BrowserPoint(hand+6), BrowserPoint(hand+8));
        if (palm <= 5f) return;
        pinched = Vector2.Distance(BrowserPoint(hand+4), tip) < palm * (pinched ? .52f : .34f);
        pinchTip = tip;
        pinchFrame = Time.frameCount;
    }
}
#endif
