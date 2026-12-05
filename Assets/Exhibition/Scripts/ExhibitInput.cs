using UnityEngine;
using UnityEngine.SceneManagement;

namespace Pinosaur.Exhibition
{
    // All three stations share one running camera, including the photo screen.
    public sealed class ExhibitInput : MonoBehaviour
    {
        public static ExhibitInput Current { get; private set; }
        [SerializeField] RightHandIndexRayProvider hands;
        public static bool MouseMode { get; private set; }
        public bool IsSimulated => MouseMode;
        public bool FreshPair => hands && hands.HasTwoTips && !hands.TipDataIsPredicted;
        void Awake()
        {
            Current = this;
            // Tracking annotations are input data only, behind the exhibit camera.
            transform.position=Vector3.back*100f;
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-exhibitMouse") >= 0)
            {
                MouseMode = true;
                hands.handLandmarkerRunner.gameObject.SetActive(false);
                hands.enabled = false;
            }
            DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += OnSceneLoaded;
        }
        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single && !ExhibitStation.IsExhibit(scene.name))
                Destroy(gameObject);
        }
        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (Current == this) { Current = null; MouseMode = false; }
        }
        void Update()
        {
            if (Input.GetKeyDown(KeyCode.F2)) MouseMode = !MouseMode;
        }
        public bool Basket(Camera cam, out Vector2 point, out float angle, out float width, out bool cupped)
        {
            point = default; angle = 0; width = 1.8f; cupped = false;
            if (MouseMode)
            {
                point = cam.ScreenToWorldPoint(Input.mousePosition);
                angle = Input.GetKey(KeyCode.Q) ? 50 : Input.GetKey(KeyCode.E) ? -50 : 0;
                cupped = Input.GetMouseButton(0);
                return true;
            }
            if (!FreshPair) return false;
            Vector2 a = cam.ScreenToWorldPoint(hands.TipScreenA);
            Vector2 b = cam.ScreenToWorldPoint(hands.TipScreenB);
            Vector2 span = b - a;
            point = (a + b) * .5f;
            angle = Mathf.Atan2(span.y, span.x) * Mathf.Rad2Deg;
            float separation = span.magnitude;
            if (separation < .48f || separation > 5.0f) return false;
            width = Mathf.Clamp(separation, .85f, 3.0f);
            // Level rim and raised index tips relative to the second joints.
            float minimumRise = cam.pixelHeight * .006f;
            cupped = Mathf.Abs(angle) < 16f && separation > .75f &&
                hands.TipScreenA.y - hands.PipScreenA.y > minimumRise &&
                hands.TipScreenB.y - hands.PipScreenB.y > minimumRise;
            return true;
        }
        public bool Pointer(out Vector2 pixel)
        {
            pixel = Input.mousePosition;
            if (MouseMode) return true;
            if (!hands || hands.TipDataIsPredicted) return false;
            if (hands.HasOneTip) pixel = hands.TipScreenSingle;
            else if (hands.HasTwoTips) pixel = hands.TipScreenB;
            else return false;
            return true;
        }
    }
}
