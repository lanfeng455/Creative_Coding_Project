using UnityEngine;

namespace Pinosaur.Exhibition
{
    [DisallowMultipleComponent]
    public sealed class B2PalmBasket : MonoBehaviour
    {
        [SerializeField] B1LayerConfig world;
        [SerializeField] DinoAgentB1 dino;
        [SerializeField] TypeWriterB1 writer;
        [SerializeField] Transform handTrackingSource;

        Camera lens;
        ExhibitRound round;
        ExhibitView view;
        bool mouse;

        internal string AlternateWord => dino.Homecoming && dino.Homecoming.Choosing ? PorchHomecoming.Bell : null;
        internal string PrimaryWord => AlternateWord!=null ? PorchHomecoming.Lamp : dino.RequestedWord;
        internal Rect Playfield { get; private set; }
        internal PorchHomecoming Homecoming => dino.Homecoming;

        void Start()
        {
            lens=Camera.main;
            if(!world || !dino || !writer || !lens || !handTrackingSource)
            {
                Debug.LogError("B2 hand basket is missing a scene reference.",this);
                enabled=false;
                return;
            }
            var palms=gameObject.AddComponent<PalmBasketTracking>();
            palms.Connect(handTrackingSource);
            view=new ExhibitView(lens,transform);
            round=gameObject.AddComponent<ExhibitRound>();
            round.BeginB2(this,palms,view);
        }

        void Update()
        {
            if(Input.GetKeyDown(KeyCode.F2)) mouse=!mouse;
            var bottom=lens.ViewportToWorldPoint(new Vector3(0,0,-lens.transform.position.z));
            var top=lens.ViewportToWorldPoint(new Vector3(1,1,-lens.transform.position.z));
            Playfield=Rect.MinMaxRect(Mathf.Max(bottom.x,world.boundsXMin),Mathf.Max(bottom.y,world.lowerGroundY),
                Mathf.Min(top.x,world.boundsXMax),Mathf.Min(top.y,world.GetLowerPlayfieldTop()));
            round.TickB2(lens,mouse,view);
        }

        internal Rect BasketRange(float width)
        {
            float half = width * .5f + .1f;
            return Rect.MinMaxRect(Playfield.xMin+half, Playfield.yMin+.93f, Playfield.xMax-half, Playfield.yMax-1.35f);
        }

        internal Vector2 BasketPosition(PalmBasketTracking palms,bool simulate)
        {
            Rect range = BasketRange(palms.Width);
            if(simulate)
            {
                var at=lens.ScreenToWorldPoint(Input.mousePosition);
                return new Vector2(Mathf.Clamp(at.x,range.xMin,range.xMax),Mathf.Clamp(at.y,range.yMin,range.yMax));
            }
            Vector2 p=palms.Position;
            return new Vector2(Mathf.Lerp(range.xMin,range.xMax,Mathf.InverseLerp(-5.3f,5.3f,p.x)),
                Mathf.Lerp(range.yMin,range.yMax,Mathf.InverseLerp(-2.15f,-.32f,p.y)));
        }

        internal Vector2 DropPosition(bool bomb)
        {
            float halfWidth=Mathf.Max(0,Playfield.width*.5f-.95f);
            // Two uniform samples produce more letters near the middle, with room to move either way.
            float offset=bomb ? Random.Range(-1f,1f) : (Random.value+Random.value-1f)*.62f;
            return new Vector2(Playfield.center.x+offset*halfWidth,Playfield.yMax-.6f);
        }

        internal bool Deliver(string answer)
        {
            if(answer!=PrimaryWord && answer!=AlternateWord) return false;
            return writer.TryDeliverBasketWord(answer);
        }
    }
}
