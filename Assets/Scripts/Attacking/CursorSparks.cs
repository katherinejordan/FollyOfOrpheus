using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class CursorSparks : MonoBehaviour
{
    public Vector2 anchorViewport = new Vector2(0.5f, 0.62f);
    public float radiusFractionOfHeight = 0.16f;
    public Color color = new Color(1f, 0.82f, 0.35f, 1f);
    public Color flashColor = new Color(1f, 0.95f, 0.75f, 1f);
    public Color ringColor = new Color(1f, 0.82f, 0.35f, 0.25f);
    public float spacingPixels = 7f;
    public float lifetime = 0.4f;
    public Vector2 sizeRangePixels = new Vector2(13f, 24f);
    public float driftPixelsPerSecond = 25f;

    private class Spark
    {
        public RectTransform rect;
        public Image image;
        public float age, life, size;
        public Vector2 strokePosition, driftOffset, driftVelocity;
        public Color color;
        public bool alive;
    }

    private readonly List<Spark> pool = new List<Spark>();
    private Canvas canvas;
    private Sprite dotSprite;
    private Image ring;
    private float ringAlpha, ringTargetAlpha;
    private Vector2 strokeBoundsMin, strokeBoundsMax;
    private Vector2? lastTracedPosition;

    public int AliveCount { get; private set; }
    public Vector2 CenterPixels => new Vector2(anchorViewport.x * Screen.width, anchorViewport.y * Screen.height);
    public float RadiusPixels => radiusFractionOfHeight * Screen.height;
    private float CanvasScale => canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;

    private void Awake()
    {
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;

        Texture2D dot = Resources.Load<Texture2D>("SoftDot");
        dotSprite = SpriteFrom(dot);
        ring = CreateRingImage();
    }

    private static Sprite SpriteFrom(Texture2D texture) =>
        Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));

    private Image CreateRingImage()
    {
        var ringObject = new GameObject("AttackCircle", typeof(RectTransform), typeof(Image));
        ringObject.transform.SetParent(transform, false);
        var image = ringObject.GetComponent<Image>();
        image.sprite = SpriteFrom(GenerateRing(128, 0.06f));
        image.raycastTarget = false;
        image.color = Color.clear;
        var rect = (RectTransform)ringObject.transform;
        rect.anchorMin = rect.anchorMax = Vector2.zero;
        return image;
    }

    private static Texture2D GenerateRing(int size, float thickness)
    {
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        float radius = size * 0.5f;
        Vector2 center = new Vector2(radius, radius);
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float distanceFromCenter = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), center) / radius;
            float alpha = Mathf.Clamp01(1f - Mathf.Abs(distanceFromCenter - (1f - thickness)) / thickness);
            texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
        }
        texture.Apply();
        return texture;
    }

    public void Begin()
    {
        strokeBoundsMin = strokeBoundsMax = Vector2.zero;
        lastTracedPosition = Vector2.zero;
        ringTargetAlpha = 1f;
        Emit(Vector2.zero, 2);
    }

    public void Trace(Vector2 strokePosition)
    {
        if (lastTracedPosition == null) return;
        strokeBoundsMin = Vector2.Min(strokeBoundsMin, strokePosition);
        strokeBoundsMax = Vector2.Max(strokeBoundsMax, strokePosition);

        Vector2 from = lastTracedPosition.Value;
        float distance = Vector2.Distance(from, strokePosition);
        if (distance < spacingPixels) return;

        int sparkCount = Mathf.FloorToInt(distance / spacingPixels);
        for (int i = 1; i <= sparkCount; i++) Emit(Vector2.Lerp(from, strokePosition, i / (float)sparkCount), 1);
        lastTracedPosition = strokePosition;
    }

    public void End(bool flash)
    {
        lastTracedPosition = null;
        ringTargetAlpha = 0f;
        foreach (Spark spark in pool)
        {
            if (!spark.alive) continue;
            if (flash)
            {
                spark.color = flashColor;
                spark.size *= 1.4f;
                spark.age = Mathf.Min(spark.age, spark.life * 0.4f);
            }
            else
            {
                spark.age = Mathf.Max(spark.age, spark.life * 0.6f);
            }
        }
    }

    // The stroke is re-centred and shrunk to fit every frame, so a growing sweep never leaves the circle.
    public Vector2 ToScreen(Vector2 strokePosition)
    {
        Vector2 strokeMiddle = (strokeBoundsMin + strokeBoundsMax) * 0.5f;
        float strokeHalfSize = (strokeBoundsMax - strokeBoundsMin).magnitude * 0.5f;
        float fitRadius = RadiusPixels * 0.85f;
        float scale = strokeHalfSize > fitRadius ? fitRadius / strokeHalfSize : 1f;
        return CenterPixels + (strokePosition - strokeMiddle) * scale;
    }

    private void Emit(Vector2 strokePosition, int count)
    {
        for (int i = 0; i < count; i++)
        {
            Spark spark = GetPooledSpark();
            spark.alive = true;
            spark.age = 0f;
            spark.life = lifetime * Random.Range(0.8f, 1.2f);
            spark.size = Random.Range(sizeRangePixels.x, sizeRangePixels.y);
            spark.strokePosition = strokePosition;
            spark.driftOffset = Vector2.zero;
            spark.driftVelocity = Random.insideUnitCircle * driftPixelsPerSecond;
            spark.color = color;
            spark.rect.gameObject.SetActive(true);
            Place(spark, 1f);
        }
    }

    private Spark GetPooledSpark()
    {
        foreach (Spark spark in pool) if (!spark.alive) return spark;

        var sparkObject = new GameObject("Spark", typeof(RectTransform), typeof(Image));
        sparkObject.transform.SetParent(transform, false);
        var newSpark = new Spark { rect = (RectTransform)sparkObject.transform, image = sparkObject.GetComponent<Image>() };
        newSpark.rect.anchorMin = newSpark.rect.anchorMax = Vector2.zero;
        newSpark.image.sprite = dotSprite;
        newSpark.image.raycastTarget = false;
        pool.Add(newSpark);
        return newSpark;
    }

    private void Place(Spark spark, float lifeRemaining)
    {
        Vector2 screenPosition = ToScreen(spark.strokePosition) + spark.driftOffset;
        float distanceInsideEdge = RadiusPixels - Vector2.Distance(screenPosition, CenterPixels);
        float edgeFade = Mathf.Clamp01(distanceInsideEdge / (RadiusPixels * 0.15f));

        spark.rect.anchoredPosition = screenPosition / CanvasScale;
        float size = spark.size * (0.3f + 0.7f * lifeRemaining) / CanvasScale;
        spark.rect.sizeDelta = new Vector2(size, size);

        Color sparkColor = spark.color;
        sparkColor.a *= lifeRemaining * edgeFade;
        spark.image.color = sparkColor;
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        UpdateRing(dt);
        UpdateSparks(dt);
    }

    private void UpdateRing(float dt)
    {
        ringAlpha = Mathf.MoveTowards(ringAlpha, ringTargetAlpha, dt / 0.12f);
        var rect = (RectTransform)ring.transform;
        rect.anchoredPosition = CenterPixels / CanvasScale;
        rect.sizeDelta = Vector2.one * RadiusPixels * 2f / CanvasScale;
        Color faded = ringColor;
        faded.a *= ringAlpha;
        ring.color = faded;
    }

    private void UpdateSparks(float dt)
    {
        int alive = 0;
        foreach (Spark spark in pool)
        {
            if (!spark.alive) continue;
            spark.age += dt;
            if (spark.age >= spark.life)
            {
                spark.alive = false;
                spark.rect.gameObject.SetActive(false);
                continue;
            }
            alive++;
            spark.driftOffset += spark.driftVelocity * dt;
            Place(spark, 1f - spark.age / spark.life);
        }
        AliveCount = alive;
    }
}
