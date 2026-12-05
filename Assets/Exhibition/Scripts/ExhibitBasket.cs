using UnityEngine;

namespace Pinosaur.Exhibition
{
    public sealed class ExhibitBasket : MonoBehaviour
    {
        ExhibitRound round;
        Rigidbody2D body;
        BoxCollider2D mouth;
        LineRenderer wire;
        Material ink;
        Vector2 target;
        float tilt;
        Vector2 beforeMove;
        float beforeRotation;
        public float Width {get;private set;}
        public bool CanCatch {get;private set;}
        public static ExhibitBasket Create(Transform parent,ExhibitRound game)
        {
            var go=new GameObject("Hand basket");
            go.transform.SetParent(parent,false);
            var basket=go.AddComponent<ExhibitBasket>();
            basket.round=game;
            basket.body=go.AddComponent<Rigidbody2D>();
            basket.body.bodyType=RigidbodyType2D.Kinematic;
            basket.mouth=go.AddComponent<BoxCollider2D>(); basket.mouth.isTrigger=true;
            basket.mouth.enabled=false;
            basket.wire=go.AddComponent<LineRenderer>(); basket.wire.useWorldSpace=false;
            basket.ink=new Material(Shader.Find("Sprites/Default"));
            basket.wire.sharedMaterial=basket.ink;
            basket.wire.widthMultiplier=.038f; basket.wire.positionCount=6; basket.wire.sortingOrder=6;
            return basket;
        }
        public void Pose(bool draw, Vector2 pos,float angle,float width,bool valid)
        {
            bool wasLive=CanCatch;
            Width=width; target=pos; tilt=angle; CanCatch=draw && valid && round;
            wire.enabled=draw;
            if(!draw){ mouth.enabled=false; return; }
            if (!wasLive) { body.position=pos; body.rotation=angle; }
            float half=width*.5f;
            wire.SetPosition(0,new Vector3(-half-.09f,.04f));
            wire.SetPosition(1,new Vector3(-half,.04f));
            wire.SetPosition(2,new Vector3(-half*.67f,-.51f));
            wire.SetPosition(3,new Vector3(half*.67f,-.51f));
            wire.SetPosition(4,new Vector3(half,.04f));
            wire.SetPosition(5,new Vector3(half+.09f,.04f));
            wire.startColor=wire.endColor=valid ? ExhibitView.Mint : ExhibitView.Muted;
            mouth.size=new Vector2(width,.16f); mouth.offset=new Vector2(0,-.05f);
            mouth.enabled=CanCatch && Mathf.Abs(angle)<32f;
        }
        void FixedUpdate()
        {
            beforeMove=body.position;beforeRotation=body.rotation;
            body.MovePosition(target);body.MoveRotation(tilt);
        }
        void OnTriggerEnter2D(Collider2D other)
        {
            if (!CanCatch || !mouth.enabled || !other.TryGetComponent<ExhibitDrop>(out var drop)) return;
            if(!round.UsesPalmBasket) round.Catch(drop);
            else CatchThroughOpening(drop);
        }
        void OnTriggerStay2D(Collider2D other)
        {
            if(CanCatch && mouth.enabled && round.UsesPalmBasket && other.TryGetComponent<ExhibitDrop>(out var drop))
                CatchThroughOpening(drop);
        }
        void CatchThroughOpening(ExhibitDrop drop)
        {
            Vector2 previous=Quaternion.Euler(0,0,-beforeRotation)*(drop.PreviousPosition-beforeMove);
            Vector2 now=transform.InverseTransformPoint(drop.transform.position);
            if(previous.y<0 || now.y>0 || previous.y<=now.y) return;
            float crossingX=Mathf.Lerp(previous.x,now.x,previous.y/(previous.y-now.y));
            if(Mathf.Abs(crossingX)<=Width*.5f) round.Catch(drop);
        }
        void OnDestroy(){if(ink)Destroy(ink);}
    }
}
