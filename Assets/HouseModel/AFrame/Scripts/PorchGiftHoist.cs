using System;
using UnityEngine;
using Shape = AFrameHouseVisual.Shape;

// Owns the porch pulley from the last catch until the gift is on the eave.
internal sealed class PorchGiftHoist
{
    enum Stage { Lower, Offer, Latched, Reel }

    const float CarryHeight = .29f;
    const float RingDepth = .19f; // Centre of the brass loop in the gift mesh.
    static readonly Color Rope = new Color(.72f,.47f,.25f);
    static readonly Color Gold = new Color(1f,.77f,.39f);
    readonly PorchDetails porch;
    readonly Transform actor, arm, hook, wheel;
    readonly LineRenderer cord;
    readonly Vector3 stance, bodyScale, shoulder, restTip, offerTip;
    readonly Quaternion restRotation;
    readonly Action chime;
    readonly bool lamp, startedHigh;
    readonly float floor;
    Stage stage;
    internal bool OnHook => stage == Stage.Latched || stage == Stage.Reel;
    float time, lowest, seatTime, latchHeight;
    Vector3 catchOffset, reelFrom;
    Quaternion catchRotation;

    static float Ease(float a, float b, float t) => Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(a,b,t));
    // Two rope strokes with a short re-grip between them.
    static float Travel(float t) => .54f*Ease(0f,.48f,t) + .46f*Ease(.54f,1f,t);

    internal PorchGiftHoist(PorchDetails details, DinoAgentB1 dinosaur, Transform basket, Rect range,
        bool isLamp, Action ringBell)
    {
        porch=details; lamp=isLamp; chime=ringBell;
        actor=dinosaur.transform;
        stance=actor.position; restRotation=actor.localRotation;
        bodyScale=actor.localScale;
        bodyScale.x=Mathf.Abs(bodyScale.x); // The hook is to the right of the porch step.
        actor.localScale=bodyScale;
        var sprite=dinosaur.GetComponent<SpriteRenderer>().sprite.bounds;
        shoulder=new Vector3(sprite.center.x+sprite.size.x*.15f, sprite.min.y+sprite.size.y*.49f, 0);
        floor=range.yMin;
        lowest=basket.position.y;
        startedHigh=lowest>=range.yMax-.20f;
        float offerHeight=Mathf.Clamp(lowest+.28f, floor+.30f, range.yMax-.025f);
        restTip=porch.Hook+Vector3.down*RingDepth;
        offerTip=new Vector3(Mathf.Clamp(restTip.x,range.xMin,range.xMax),offerHeight+CarryHeight-RingDepth,restTip.z);

        porch.MakeGift(lamp,basket.position,false);
        porch.Gift.SetParent(basket,false);
        porch.Gift.localPosition=new Vector3(0,CarryHeight,-.1f);
        porch.Gift.localScale=Vector3.one*.15f;
        if(lamp) porch.BasketLampLight(.24f);
        porch.Message(lamp ? "Hang the lantern" : "Hang the bell", "Lift the gift to the hook.");

        var s=new Shape();
        s.Beam(new Vector2(-.16f,.12f),Vector2.zero,.065f,new Color(.27f,.19f,.13f));
        PorchDetails.Ring(s,Vector2.zero,.083f,.038f,Gold);
        s.BevelBox(Vector2.zero,new Vector2(.06f,.06f),Rope);
        wheel=porch.Part("Porch pulley",porch.transform,Vector3.zero,s,12);
        wheel.position=porch.Hook+new Vector3(-.085f,.16f,0);
        s=new Shape();
        s.Beam(new(-.085f,.16f),new(-.085f,.01f),.042f,Gold);
        s.Beam(new(-.085f,.01f),new(-.04f,-.044f),.042f,Gold);
        s.Beam(new(-.04f,-.044f),new(.028f,-.021f),.042f,Gold);
        s.Beam(new(.028f,-.021f),new(.032f,.042f),.035f,Gold);
        hook=porch.Part("Traveling brass hook",porch.transform,Vector3.zero,s,16);
        s=new Shape();
        s.Beam(Vector2.zero,new(.18f,-.015f),.085f,new Color(.89f,.66f,.31f));
        s.BevelBox(new(.20f,0),new(.11f,.092f),new Color(1f,.84f,.43f));
        arm=porch.Part("Rope paw",porch.transform,Vector3.zero,s,15);
        cord=new GameObject("Pulley cord").AddComponent<LineRenderer>();
        cord.transform.SetParent(porch.transform,false);
        cord.sharedMaterial=wheel.GetComponent<MeshRenderer>().sharedMaterial;
        cord.useWorldSpace=true; cord.widthMultiplier=.029f; cord.numCornerVertices=3;
        cord.sortingOrder=12; cord.startColor=cord.endColor=Rope; cord.positionCount=8;
        Pose(0,0,0);
        DrawCord(restTip);
    }

    internal bool Tick(Vector2 center, float width, bool handsReady, float dt)
    {
        time+=dt;
        if(handsReady) lowest=Mathf.Min(lowest,center.y);
        switch(stage)
        {
            case Stage.Lower:
                // Look up, reach for the line, then let its weight carry the hook down.
                float reach=Ease(.24f,.64f,time);
                float pay=Mathf.Clamp01((time-.66f)/1.65f);
                float stroke=Mathf.Sin(pay*4f*Mathf.PI);
                Pose(reach,reach*(1f+.45f*stroke),5f*Ease(0,.22f,time)*(1-reach));
                porch.Gift.localScale=Vector3.one*Mathf.Lerp(.15f,1f,Ease(0,.32f,time));
                var tip=Vector3.Lerp(restTip,offerTip,Travel(pay));
                tip.x+=.09f*Mathf.Sin(pay*3f*Mathf.PI)*Mathf.Sin(pay*Mathf.PI);
                DrawCord(tip);
                if(pay>=1f) Next(Stage.Offer);
                break;
            case Stage.Offer:
                Pose(1,1+.09f*Mathf.Sin(time*3),0);
                float distance=Mathf.Abs(center.x-offerTip.x);
                float tolerance=width*.5f;
                var target=offerTip;
                target.x+=Mathf.Clamp(center.x-offerTip.x,-.22f,.22f)*(1-Ease(tolerance,tolerance+.45f,distance));
                DrawCord(Vector3.Lerp(hook.position,target,1-Mathf.Exp(-12f*dt)));
                bool lifted=center.y-lowest>=.14f || startedHigh;
                bool highEnough=center.y+CarryHeight-RingDepth>=offerTip.y-.07f;
                seatTime=handsReady && distance<=tolerance && highEnough && lifted ? seatTime+dt : 0;
                if(seatTime>=.15f)
                {
                    var gift=porch.Gift;
                    gift.SetParent(porch.transform,true);
                    catchOffset=gift.position-(hook.position+Vector3.up*RingDepth);
                    catchRotation=gift.localRotation;
                    latchHeight=center.y;
                    if(lamp) porch.BasketLampLight(1f);
                    AudioManager.Play(Sfx.WoodPlace);
                    porch.Message("It's hooked!", "Lower your hands.");
                    Next(Stage.Latched);
                }
                break;
            case Stage.Latched:
                float settled=Ease(0,.22f,time);
                Pose(1,1-.18f*Mathf.Sin(Mathf.PI*settled),0);
                DrawCord(hook.position);
                porch.Gift.position=hook.position+Vector3.up*RingDepth+catchOffset*(1-settled);
                porch.Gift.localRotation=Quaternion.Slerp(catchRotation,Quaternion.identity,settled);
                float release=Mathf.Clamp((latchHeight-floor)*.65f,.07f,.19f);
                if(settled>=1 && handsReady && center.y<=latchHeight-release)
                {
                    if(!lamp) chime();
                    reelFrom=hook.position;
                    porch.Message(null,null);
                    Next(Stage.Reel);
                }
                break;
            case Stage.Reel:
                float pull=Mathf.Clamp01((time-.16f)/1.55f);
                float tension=Mathf.Sin(pull*2*Mathf.PI); tension*=tension;
                float grip=1-Ease(1.7f,2.04f,time);
                Pose(grip,grip*(1-2.3f*tension),0);
                var rising=Vector3.Lerp(reelFrom,restTip,Travel(pull));
                DrawCord(rising);
                float swing=(lamp ? 4f : 17f)*Mathf.Sin(time*9f)*Mathf.Exp(-2.3f*time);
                porch.Gift.localRotation=Quaternion.Euler(0,0,swing);
                porch.Gift.position=rising+porch.Gift.rotation*(Vector3.up*RingDepth);
                if(time<2.04f) break;
                porch.Gift.localRotation=Quaternion.identity;
                porch.Mount();
                Pose(0,0,0);
                arm.gameObject.SetActive(false);
                cord.positionCount=2;
                cord.SetPosition(0,wheel.position+Vector3.right*.083f);
                cord.SetPosition(1,hook.position+new Vector3(-.085f,.16f));
                return true;
        }
        return false;
    }

    void Next(Stage next) { stage=next; time=0; }

    void Pose(float reach,float effort,float glance)
    {
        actor.position=stance+Vector3.right*(.038f*effort);
        actor.localRotation=restRotation*Quaternion.Euler(0,0,glance-5.5f*effort);
        actor.localScale=new Vector3(bodyScale.x*(1+.018f*effort),bodyScale.y*(1-.025f*effort),bodyScale.z);
        arm.position=actor.TransformPoint(shoulder);
        arm.rotation=Quaternion.Euler(0,0,Mathf.Lerp(-46f,49f,reach)-15f*effort);
        arm.localScale=Vector3.one*reach;
    }

    void DrawCord(Vector3 tip)
    {
        hook.position=tip;
        var axle=wheel.position;
        var grip=arm.TransformPoint(new Vector3(.21f,0));
        if(stage==Stage.Reel) grip=Vector3.Lerp(grip,axle+Vector3.left*.083f,Ease(1.7f,2.04f,time));
        var hanging=tip+new Vector3(-.085f,.16f);
        cord.SetPosition(0,grip);
        cord.SetPosition(1,Vector3.Lerp(grip,axle,.46f)+Vector3.down*.055f);
        cord.SetPosition(2,axle+new Vector3(-.083f,0));
        cord.SetPosition(3,axle+new Vector3(-.052f,.067f));
        cord.SetPosition(4,axle+new Vector3(.052f,.067f));
        cord.SetPosition(5,axle+new Vector3(.083f,0));
        cord.SetPosition(6,Vector3.Lerp(axle+Vector3.right*.083f,hanging,.5f));
        cord.SetPosition(7,hanging);
    }
}
