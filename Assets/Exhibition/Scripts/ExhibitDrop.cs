using TMPro;
using UnityEngine;

namespace Pinosaur.Exhibition
{
    public sealed class ExhibitDrop : MonoBehaviour
    {
        public char Glyph {get;private set;}
        public int Question {get;private set;}
        public bool Falling {get;private set;}
        public Vector2 PreviousPosition {get;private set;}
        Rigidbody2D body;
        CircleCollider2D hit;
        TextMeshPro text;
        TrailRenderer trail;
        public void Initialize(char glyph,int question,Material material,float speed,
            Color? letterColor=null,Sprite bombSprite=null)
        {
            Glyph=glyph; Question=question; Falling=true; PreviousPosition=transform.position;
            bool bomb=glyph=='!';
            Color tint=bomb ? ExhibitView.Alert : (letterColor ?? ExhibitView.Muted);
            if(bomb && bombSprite)
            {
                var icon=new GameObject("Bomb icon").AddComponent<SpriteRenderer>();
                icon.transform.SetParent(transform,false);
                icon.sprite=bombSprite;
                icon.sortingOrder=4;
            }
            else
            {
                text=B1Text.Make("Glyph",transform,3.6f,tint,4);
                text.font=ExhibitView.TerminalFont;
                text.text=bomb ? "[!]" : glyph.ToString();
            }
            body=gameObject.AddComponent<Rigidbody2D>(); body.gravityScale=0;
            body.freezeRotation=true; body.linearVelocity=Vector2.down*speed;
            body.collisionDetectionMode=CollisionDetectionMode2D.Continuous;
            hit=gameObject.AddComponent<CircleCollider2D>();hit.radius=.14f;
            hit.isTrigger=true;
            trail=gameObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial=material; trail.time=.25f; trail.startWidth=.045f; trail.endWidth=.006f;
            trail.minVertexDistance=.035f; trail.sortingOrder=1;
            Color c=tint; c.a=.5f; trail.startColor=c; c.a=0; trail.endColor=c;
        }
        public void Hold(Transform parent)
        {
            Falling=false; hit.enabled=false; body.simulated=false;
            trail.Clear();trail.emitting=false;
            if(text) text.color=Color.white;
            transform.SetParent(parent,true); transform.localRotation=Quaternion.identity;
        }
        public void Eject(Vector2 velocity)
        {
            gameObject.SetActive(true);
            transform.SetParent(null,true); body.simulated=true; body.gravityScale=.8f;
            body.linearVelocity=velocity; body.freezeRotation=false; body.angularVelocity=velocity.x*55f;
            if(text) text.color=ExhibitView.Alert;
            trail.emitting=true;
        }
        void FixedUpdate(){if(Falling)PreviousPosition=body.position;}
        void Update(){if(transform.position.y < -4.2f) Destroy(gameObject);}
    }
}
