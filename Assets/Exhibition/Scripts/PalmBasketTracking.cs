using System.Diagnostics;
using UnityEngine;
#if !UNITY_WEBGL || UNITY_EDITOR
using Mediapipe.Tasks.Vision.HandLandmarker;
using Mediapipe.Unity.Sample.HandLandmarkDetection;
#endif

namespace Pinosaur.Exhibition
{
    // Owns only immutable copies of hand measurements, never a camera or a model result.
    public sealed class PalmBasketTracking : MonoBehaviour
    {
        struct Hand
        {
            public Vector2 centre, across;
            public bool curled;
        }
        struct Frame
        {
            public Hand a, b;
            public int count;
            public double time;
        }
        readonly object frameLock = new object();
        Frame latest;
        const double TrackingGrace = .2;
        double lastTracked = -1;
        double lastSample = -1, startHold = -1, lastCup = -1;
        Vector2 neutral, centre;
        float level, angle, neutralSpan;
        bool calibrated, live, mouse, reverse;
        public float Progress { get; private set; }
        public bool Calibrated => calibrated;
        public bool CanPour { get; private set; }
        public double PoseTime => mouse ? Time.unscaledTimeAsDouble : lastTracked;
        public Vector2 Position { get; private set; } = new Vector2(0,-1.4f);
        public float Angle { get; private set; }
        public float Width { get; private set; } = 1.8f;
        public string Hint { get; private set; } = "Show both palms to the camera";
        public bool SawCameraFrame { get; private set; }
        public int HandsSeen { get; private set; }
#if !UNITY_WEBGL || UNITY_EDITOR
        HandLandmarkerRunner runner;
        public void Connect(Component source)
        {
            if(runner) runner.HandFrame-=Receive;
            runner=source ? source.GetComponentInChildren<HandLandmarkerRunner>(true) : null;
            if(runner) runner.HandFrame+=Receive;
        }
        void OnDestroy(){ if(runner) runner.HandFrame-=Receive; }
        void Receive(HandLandmarkerResult result)
        {
            var f=new Frame {time=Now, count=result.handLandmarks?.Count ?? 0};
            if(f.count==2)
            {
                if (!Measure(result,0,out f.a) || !Measure(result,1,out f.b)) f.count=0;
            }
            lock(frameLock) latest=f;
        }
        static bool Measure(HandLandmarkerResult result,int index,out Hand hand)
        {
            hand=default;
            var marks=result.handLandmarks[index].landmarks;
            if(marks==null || marks.Count<21 || result.handWorldLandmarks==null ||
                result.handWorldLandmarks.Count<=index) return false;
            var joints=result.handWorldLandmarks[index].landmarks;
            if(joints==null || joints.Count<21)return false;
            Vector2 ImagePoint(int i) => new Vector2(marks[i].x,1f-marks[i].y);
            Vector3 Joint(int i) => new Vector3(joints[i].x,joints[i].y,joints[i].z);
            hand.centre=(ImagePoint(0)+ImagePoint(5)+ImagePoint(9)+ImagePoint(17))*.25f;
            hand.across=ImagePoint(17)-ImagePoint(5);
            int bent=0;
            // Finger chord / finger path measures flexion regardless of camera angle.
            // A relaxed curve passes; both a fully straight fan and a tight fist fail.
            for(int knuckle=5;knuckle<=17;knuckle+=4)
            {
                var a=Joint(knuckle);var b=Joint(knuckle+1);var c=Joint(knuckle+2);var d=Joint(knuckle+3);
                float length=(a-b).magnitude+(b-c).magnitude+(c-d).magnitude;
                float ratio=(a-d).magnitude/Mathf.Max(.0001f,length);
                if(ratio>=.42f && ratio<=.988f)bent++;
            }
            hand.curled=bent>=2;
            return true;
        }
#else
        public void Connect(Component source) {}
#endif
        static double Now => Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency;

        public void ResetPose()
        {
            calibrated=live=CanPour=false;Progress=0;startHold=lastCup=lastSample=lastTracked=-1;
            Width=1.8f;Angle=0;Position=new Vector2(0,-1.4f);
        }
        bool Lost(string hint)
        {
            startHold=lastCup=-1;live=CanPour=false;Hint=hint;
            if(!calibrated)Progress=0;
            return false;
        }
        public bool Read(Camera lens,bool simulate,bool allowRelaxedHands=false)
        {
            if(mouse!=simulate){mouse=simulate;ResetPose();}
            if(Input.GetKeyDown(KeyCode.R)) ResetPose();
            if(Input.GetKeyDown(KeyCode.M)){reverse=!reverse;ResetPose();}
            if(mouse)
            {
                bool held=Input.GetMouseButton(0);
                if(!calibrated)
                {
                    Progress=held?Mathf.Min(1,Progress+Time.unscaledDeltaTime/3f):0;
                    calibrated=Progress>=1;Hint="Mouse test: hold left click for 3 seconds";
                }
                var p=lens.ScreenToWorldPoint(Input.mousePosition);
                Position=new Vector2(Mathf.Clamp(p.x,-5.25f,5.25f),Mathf.Clamp(p.y,-2.15f,-.32f));
                Angle=Input.GetKey(KeyCode.Q)?40:Input.GetKey(KeyCode.E)?-40:0;
                CanPour=calibrated;
                return calibrated;
            }
            Frame f;
            lock(frameLock) f=latest;
            float aspect=lens.aspect;
#if !UNITY_WEBGL || UNITY_EDITOR
            var source=Mediapipe.Unity.Sample.ImageSourceProvider.ImageSource;
            if(source!=null && source.isPrepared && source.textureHeight>0)
                aspect=source.textureWidth/(float)source.textureHeight;
#endif
            return ReadFrame(f,aspect,Now,allowRelaxedHands);
        }
        bool ReadFrame(Frame f,float aspect,double now,bool allowRelaxedHands)
        {
            SawCameraFrame=f.time>0;HandsSeen=f.count;
            if(!SawCameraFrame || now-f.time>(calibrated ? TrackingGrace : .23))
                return Lost(SawCameraFrame?"Tracking paused - show both palms":"Waiting for camera / F2: mouse test");
            if(f.count==1 && live && now-lastTracked<=TrackingGrace)
            {
                // Keep the last measured basket open. A held pose cannot start or extend a pour.
                CanPour=false;
                return true;
            }
            if(f.count!=2)return Lost(f.count==1?"One hand visible - leave space between your palms":"Show both palms to the camera");
            if(f.time==lastSample)return live;
            float dt=lastSample<0?0:(float)(f.time-lastSample);
            if(dt>(calibrated ? TrackingGrace : .23))Lost("Show both palms");
            lastSample=f.time;
            Vector2 span=f.b.centre-f.a.centre;
            if(span.x<0)span=-span;
            float distance=new Vector2(span.x*aspect,span.y).magnitude;
            Vector2 ImageMetric(Vector2 v)=>new Vector2(v.x*aspect,v.y);
            float palms=(ImageMetric(f.a.across).magnitude+ImageMetric(f.b.across).magnitude)*.5f;
            float spacing=distance/Mathf.Max(.01f,palms);
            if(distance<.055f || spacing<.65f || spacing>(calibrated?6f:4.8f))
                return Lost("Hold your palms side by side with a small gap");
            float rawAngle=Mathf.Atan2(span.y,span.x*aspect)*Mathf.Rad2Deg;
            Vector2 mid=(f.a.centre+f.b.centre)*.5f;
            if(reverse){mid.x=1f-mid.x;rawAngle=-rawAngle;}
            bool cupped=f.a.curled && f.b.curled;
            if(!calibrated)
            {
                if(!cupped || Mathf.Abs(rawAngle)>24)
                    return Lost(cupped?"Level your hands":"Cup both palms as if holding water");
                if(startHold<0 || (mid-neutral).magnitude>.085f || Mathf.Abs(rawAngle-level)>11)
                {
                    startHold=f.time;neutral=mid;level=rawAngle;neutralSpan=distance;
                }
                float blend=1f-Mathf.Exp(-3f*dt);
                neutral=Vector2.Lerp(neutral,mid,blend);level=Mathf.Lerp(level,rawAngle,blend);
                neutralSpan=Mathf.Lerp(neutralSpan,distance,blend);
                Progress=Mathf.Clamp01((float)(f.time-startHold)/3f);
                Hint="Hold steady";calibrated=Progress>=1;
                centre=mid;angle=level;
            }
            if(cupped)lastCup=f.time;
            if(f.time-lastCup>.45 && !(calibrated && allowRelaxedHands))
                return Lost("Cup both palms to catch again");
            bool returning=calibrated && lastTracked>=0 && (!live || !CanPour);
            float blendTime=returning ? Mathf.Min(dt,1f/30f) : dt;
            float smooth=lastTracked>=0 ? 1f-Mathf.Exp(-19f*blendTime) : 1f;
            centre=Vector2.Lerp(centre,mid,smooth);angle=Mathf.LerpAngle(angle,rawAngle,smooth);
            Position=new Vector2(Mathf.Clamp((centre.x-neutral.x)*22f,-5.3f,5.3f),
                Mathf.Clamp(-1.35f+(centre.y-neutral.y)*7f,-2.15f,-.32f));
            Angle=Mathf.Clamp(Mathf.DeltaAngle(level,angle),-68,68);
            float measuredWidth=Mathf.Clamp(1.8f*distance/Mathf.Max(.055f,neutralSpan),1.45f,2.15f);
            Width=Mathf.Lerp(Width,measuredWidth,smooth);
            live=calibrated;
            CanPour=live && cupped && (!returning || Mathf.Abs(Mathf.DeltaAngle(level,rawAngle))<16f);
            if(live)lastTracked=f.time;
            if(live) Hint="Basket ready";
            return live;
        }
    }
}
