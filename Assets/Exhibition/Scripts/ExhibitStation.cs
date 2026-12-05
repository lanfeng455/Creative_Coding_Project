using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Pinosaur.Exhibition
{
    public sealed class ExhibitStation : MonoBehaviour
    {
        public const string Menu = "ExhibitMenu", Game = "ExhibitGame", Scores = "ExhibitScores";
        public const string Practice = "PalmBasketPractice";
        public static bool IsExhibit(string s) => s == Menu || s == Game || s == Scores || s == Practice;
        public static int LastScore { get; internal set; }
        [SerializeField] GameObject trackingRig;
        [SerializeField] Sprite dinosaur;
        [SerializeField] Shader portraitShader;
        [SerializeField, Min(10)] float roundSeconds = 60;
        [SerializeField, Min(10)] float wordSeconds = 18;
        [SerializeField] string[] wordBank = { "WOOD", "LAMP", "STONE", "BELL", "BEAM", "GLASS", "TILE", "PLANK" };
        ExhibitView view;
        Camera lens;
        ExhibitRound round;
        PalmBasketTracking palms;
        ExhibitResults results;
        TextMeshProUGUI prompt;
        ExhibitBasket basket;
        float ready;
        bool leaving;
        void Start()
        {
            if (!ExhibitInput.Current) Instantiate(trackingRig);
            var cameraObj = new GameObject("Exhibit camera",typeof(Camera),typeof(AudioListener));
            cameraObj.tag="MainCamera"; cameraObj.transform.SetParent(transform,false);
            cameraObj.transform.position=new Vector3(0,0,-10);
            lens=cameraObj.GetComponent<Camera>();
            lens.orthographic=true; lens.clearFlags=CameraClearFlags.SolidColor; lens.backgroundColor=ExhibitView.Ink;
            FitCamera();
            view=new ExhibitView(lens,transform);
            switch(gameObject.scene.name)
            {
                case Menu:
                    LastScore=0;
                    Stamp(-1,191,86);
                    view.Text("<mspace=0.8em>PINOSAUR</mspace>",0,97,1160,104,76,Color.white);
                    view.Text("CATCH THE WORD",0,32,900,52,30,ExhibitView.Mint);
                    view.Text("Face the camera. Lift both index fingers to form a U.",0,-32,1100,60,29,Color.white);
                    prompt=view.Text("Hold the basket level to start",0,-260,1080,54,26,ExhibitView.Muted);
                    basket=ExhibitBasket.Create(transform,null); break;
                case Practice:
                    palms=gameObject.AddComponent<PalmBasketTracking>();
                    palms.Connect(ExhibitInput.Current);
                    goto case Game;
                case Game:
                    LastScore=0;
                    round=gameObject.AddComponent<ExhibitRound>();
                    round.Begin(this,view,roundSeconds,wordSeconds,wordBank,palms);
                    break;
                case Scores:
                    results=gameObject.AddComponent<ExhibitResults>();
                    results.Begin(this,view,portraitShader,dinosaur);
                    break;
            }
        }
        void FitCamera() => lens.orthographicSize=Mathf.Max(3.6f,6.4f/lens.aspect);
        public void Stamp(float x,float y,float size)
        {
            var icon=view.Box("Pinosaur",x,y,size,size,Color.white);
            icon.sprite=dinosaur; icon.preserveAspect=true;
        }
        void LateUpdate()
        {
            if (!lens || leaving || !ExhibitInput.Current) return;
            FitCamera();
            var input=ExhibitInput.Current;
            view.Tick(input);
            if (leaving) return;
            if (round) { round.Tick(input,lens); return; }
            if (results) { results.Tick(); return; }
            bool seen=input.Basket(lens,out var point,out float angle,out float width,out bool cupped);
            // The menu demonstrates the U below the instructions.
            basket.Pose(true,new Vector2(Mathf.Clamp(point.x,-3f,3f),-1.5f),angle,width,seen);
            ready = seen && cupped ? ready + Time.unscaledDeltaTime : 0;
            prompt.text=ready>0 ? "STARTING  /  "+Mathf.Max(1,Mathf.CeilToInt(3-ready)) :
                input.IsSimulated ? "Mouse mode  /  Hold left click for 3 seconds" : "Hold the basket level to start";
            if (ready>=3) Go(Game);
        }
        public void Go(string scene)
        {
            if(leaving) return;
            leaving=true; SceneManager.LoadScene(scene);
        }
    }
}
