using System;
using UnityEngine;

/// <summary>Visual background only. The subject and world configuration are read-only inputs.</summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class ForestGladeBackground : MonoBehaviour
{
    [Serializable]
    public struct Layer
    {
        public SpriteRenderer renderer;
        public Vector2 maximumUvOffset;
    }

    [SerializeField] private B1LayerConfig world;
    [SerializeField] private Transform subject;
    [SerializeField] private Layer[] layers = Array.Empty<Layer>();
    [Header("Evening artwork (optional)")]
    [SerializeField] private Texture2D eveningGlade;
    [SerializeField] private Texture2D eveningCanopy;
    [SerializeField] private Vector3 referencePosition;
    [SerializeField, Min(0.1f)] private float response = 2.5f;
    [SerializeField, Range(0.6f, 0.9f)] private float groundLineFromTop = 0.755f;
    [Tooltip("The lower separator. Soil stops at its top edge, leaving the area below it clear.")]
    [SerializeField] private SpriteRenderer groundBottomBoundary;
    [Tooltip("Soil thickness in world units when no lower separator is assigned.")]
    [SerializeField, Range(0f, 1.5f)] private float groundEdgeThickness = 0.54f;
    private Vector2 smoothedOffset;
    private MaterialPropertyBlock properties;
    private BossSkyTransition bossSky;
    private static readonly int Scroll = Shader.PropertyToID("_Scroll");
    private static readonly int ClipRect = Shader.PropertyToID("_ClipRect");
    private static readonly int CalmTint = Shader.PropertyToID("_CalmTint");
    private static readonly int CalmPainting = Shader.PropertyToID("_CalmPainting");
    private static readonly int CalmMapping = Shader.PropertyToID("_CalmMapping");
    private static readonly int CalmFloor = Shader.PropertyToID("_CalmFloor");

    public void Configure(B1LayerConfig configuration, Transform target, Layer[] backgroundLayers,
        SpriteRenderer bottomBoundary = null)
    {
        world = configuration;
        subject = target;
        layers = backgroundLayers;
        groundBottomBoundary = bottomBoundary;
        referencePosition = target != null ? target.position : Vector3.zero;
        smoothedOffset = Vector2.zero;
        UpdateParallax(0f);
    }

    private void OnEnable()
    {
        if (Application.IsPlaying(gameObject) && (gameObject.scene.name == "TemplateB2" || gameObject.scene.name == "TemplateD"))
        {
            if (!TryGetComponent(out bossSky)) bossSky = gameObject.AddComponent<BossSkyTransition>();
            bossSky.Bind(layers);
        }
        smoothedOffset = Vector2.zero;
        foreach (var layer in layers)
            if (layer.renderer != null) layer.renderer.enabled = true;
        UpdateParallax(0f);
    }

    private void LateUpdate() => UpdateParallax(Time.deltaTime);

    /// <summary>Also usable in an editor preview with a temporary stand-in target.</summary>
    public void UpdateParallax(float deltaTime)
    {
        if (world == null) return;
        properties ??= new MaterialPropertyBlock();
        float width = world.boundsXMax - world.boundsXMin;
        if (width <= 0f) return;
        float top = world.upperCeilingY + 0.4f;
        float height = (top - world.upperFloorY) / groundLineFromTop;
        if (height <= 0f) return;
        float bottom = top - height;
        float visibleBottom = groundBottomBoundary != null
            ? groundBottomBoundary.bounds.max.y
            : world.GetLowerPlayfieldTop(groundEdgeThickness);
        visibleBottom = Mathf.Clamp(visibleBottom, bottom, world.upperFloorY);
        Vector2 target = Vector2.zero;
        if (subject != null)
        {
            Vector3 displacement = subject.position - referencePosition;
            target = new Vector2(Mathf.Clamp(displacement.x / (width * 0.5f), -1f, 1f),
                Mathf.Clamp(displacement.y / 2f, -1f, 1f));
        }
        smoothedOffset = Vector2.Lerp(smoothedOffset, target,
            1f - Mathf.Exp(-response * Mathf.Max(0f, deltaTime)));

        for (int i = 0; i < layers.Length; i++)
        {
            Layer layer = layers[i];
            SpriteRenderer sprite = layer.renderer;
            if (sprite == null || sprite.sprite == null) continue;
            // Every image keeps the same full canvas. Only sampling moves; the
            // stage boundary, fixed ground and lower interaction area never drift.
            sprite.transform.position = new Vector3((world.boundsXMin + world.boundsXMax) * 0.5f,
                (top + bottom) * 0.5f, 5f - i * 0.02f);
            Vector3 size = sprite.sprite.bounds.size;
            sprite.transform.localScale = new Vector3(width / size.x, height / size.y, 1f);
            // The existing screen-space-camera backdrop uses order 0 at z=90.
            // Match that order and sort our five layers by depth, ahead of the
            // backdrop but behind gameplay at z=0. Negative orders hide in Play Mode.
            sprite.sortingOrder = 0;
            float right = i == 3 ? world.upperFloorXMax : world.boundsXMax;
            properties.Clear();
            properties.SetVector(ClipRect, new Vector4(world.boundsXMin,
                visibleBottom, right, top));
            properties.SetVector(Scroll, new Vector4(smoothedOffset.x * layer.maximumUvOffset.x,
                smoothedOffset.y * layer.maximumUvOffset.y, 0f, 0f));
            if (eveningGlade && eveningCanopy)
            {
                // Meet the photo backdrop at its grass edge, above the existing platform.
                properties.SetFloat(CalmFloor, 1f - groundLineFromTop + .015f / height);
                ApplyEveningLayer(i, width, top - world.upperFloorY);
            }
            if (bossSky && bossSky.isActiveAndEnabled) bossSky.ApplyLayer(properties, i);
            sprite.SetPropertyBlock(properties);
        }
    }

    private void ApplyEveningLayer(int index, float stageWidth, float forestHeight)
    {
        // This painting already contains the ridges and distant trees. Keep their old
        // renderers available for the five-layer Boss reveal.
        switch (index)
        {
            case 0:
                SetPainting(eveningGlade, .477f, 1f, new Color(.85f, .83f, .80f));
                break;
            case 1:
            case 2:
                properties.SetColor(CalmTint, Color.clear);
                break;
            case 4:
                // The upper 42% is the overhanging branch used in the photo scene.
                float canopyWidth = forestHeight * eveningCanopy.width / (eveningCanopy.height * .42f);
                SetPainting(eveningCanopy, .42f, Mathf.Min(canopyWidth / stageWidth, .375f),
                    new Color(.88f, .85f, .80f));
                break;
        }
    }

    private void SetPainting(Texture2D texture, float upperFraction, float widthFraction, Color tint)
    {
        // Align the bottom of the crop to the dinosaur's floor and the right edge
        // to the stage. Scroll remains independent for the far painting and the canopy.
        float sx = 1f / widthFraction;
        float sy = upperFraction / groundLineFromTop;
        properties.SetTexture(CalmPainting, texture);
        properties.SetVector(CalmMapping, new Vector4(sx, sy, 1f - sx, 1f - sy));
        properties.SetColor(CalmTint, tint);
    }

    private void OnDisable()
    {
        foreach (var layer in layers)
            if (layer.renderer != null) layer.renderer.enabled = false;
    }
}
