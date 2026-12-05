using UnityEngine;
using UnityEngine.Rendering;

namespace Pinosaur.Exhibition
{
    // The photo sequence owns this object's lifetime, the actor motion and the wand.
    [DisallowMultipleComponent]
    public sealed class FinaleForestArt : MonoBehaviour
    {
        [SerializeField] Texture2D glade;
        [SerializeField] Sprite rightBough;
        [SerializeField] Sprite honeyDinosaur;
        [SerializeField] SpriteRenderer actor;
        [SerializeField] B1LayerConfig world;

        Sprite upper, crown;
        SpriteRenderer sky, bough, skin;
        Camera lens;
        float fade;

        void Awake()
        {
            lens = Camera.main;
            // Crop the painted clearing at its grass line to meet the existing stage.
            int grass = Mathf.RoundToInt(glade.height * .523f);
            upper = Sprite.Create(glade, new Rect(0, grass, glade.width, glade.height - grass),
                new Vector2(.5f, 0), 100, 0, SpriteMeshType.FullRect);
            sky = Layer("Sunset ridges", upper, transform, 0);
            // Retain the scale of the overhanging canopy; only its upper section is above the stage.
            Rect branchRect = rightBough.rect;
            branchRect.yMin = branchRect.yMax - Mathf.RoundToInt(branchRect.height * .42f);
            crown = Sprite.Create(rightBough.texture, branchRect, new Vector2(.5f, 0),
                rightBough.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            bough = Layer("Right woodland", crown, transform, actor.sortingOrder + 1);

            skin = Layer("Honey dinosaur", honeyDinosaur, actor.transform, actor.sortingOrder);
            skin.flipX = actor.flipX;
            skin.color = new Color(.82f, .72f, .61f);
            // Register the painted fist against the existing wand without moving its socket.
            skin.transform.localPosition = new Vector3(0, .368f, 0);
            skin.transform.localScale = Vector3.one * .0455f;
        }

        SpriteRenderer Layer(string label, Sprite sprite, Transform parent, int order)
        {
            var layer = new GameObject(label).AddComponent<SpriteRenderer>();
            layer.transform.SetParent(parent, false);
            layer.sprite = sprite;
            layer.sharedMaterial = actor.sharedMaterial;
            layer.sortingLayerID = actor.sortingLayerID;
            layer.sortingOrder = order;
            return layer;
        }

        void OnEnable()
        {
            // Its original bounds still drive the existing entrance and exit timing.
            actor.forceRenderingOff = true;
            sky.enabled = bough.enabled = skin.enabled = true;
            fade = 0;
            RenderPipelineManager.beginCameraRendering += BeforeCameraRender;
            Layout();
        }

        void LateUpdate()
        {
            fade = Mathf.MoveTowards(fade, 1, Time.deltaTime / .35f);
        }

        void BeforeCameraRender(ScriptableRenderContext context, Camera camera)
        {
            // The photo preview and the game view can render the same camera at different aspects.
            if (camera == lens) Layout();
        }

        void Layout()
        {
            if (!lens) return;
            var centre = lens.transform.position;
            float halfHeight = lens.orthographicSize;
            float halfWidth = halfHeight * lens.aspect;
            float grassY = world.upperFloorY + .015f;
            float forestHeight = Mathf.Max(.01f, centre.y + halfHeight - grassY);
            float width = Mathf.Max(2 * halfWidth, 2.7f * halfHeight);
            sky.transform.position = new Vector3(centre.x, grassY, 3.8f);
            sky.transform.localScale = new Vector3(width / upper.bounds.size.x,
                forestHeight / upper.bounds.size.y, 1);

            // Keep the branches in the right margin, including on narrower displays.
            float boughWidth = Mathf.Min(forestHeight * crown.bounds.size.x / crown.bounds.size.y,
                halfWidth * .75f);
            bough.transform.localScale = new Vector3(boughWidth / crown.bounds.size.x,
                forestHeight / crown.bounds.size.y, 1);
            bough.transform.position = new Vector3(centre.x + halfWidth - boughWidth * .49f, grassY, 0);
            sky.color = new Color(.85f, .83f, .80f, fade);
            bough.color = new Color(.88f, .85f, .80f, fade);
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= BeforeCameraRender;
            if (actor) actor.forceRenderingOff = false;
            if (sky) sky.enabled = bough.enabled = skin.enabled = false;
        }
        void OnDestroy()
        {
            if (upper) Destroy(upper);
            if (crown) Destroy(crown);
        }
    }
}
