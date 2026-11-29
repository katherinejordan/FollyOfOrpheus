using UnityEngine;

public class SlashIndicator : MonoBehaviour
{
    private ParticleSystem particles;
    private Renderer body;
    private Vector2 screenDirection;
    private float bodyRadius;
    private Camera viewCamera;
    private bool hasBurst;

    private static Material sharedMaterial;

    private bool IsStabRing => screenDirection.sqrMagnitude < 0.0001f;

    private static Material Material
    {
        get
        {
            if (sharedMaterial == null) sharedMaterial = Resources.Load<Material>("EnemySlashParticles");
            return sharedMaterial;
        }
    }

    public static SlashIndicator Create(Transform parent, Renderer body, Vector2 screenDirection, Color color)
    {
        var indicatorObject = new GameObject("SlashIndicator");
        indicatorObject.transform.SetParent(parent, false);
        // Inactive while configuring, or the ParticleSystem starts playing with default settings.
        indicatorObject.SetActive(false);

        var indicator = indicatorObject.AddComponent<SlashIndicator>();
        indicator.body = body;
        indicator.screenDirection = screenDirection;
        indicator.bodyRadius = Mathf.Max(0.1f, body.bounds.extents.y);
        indicator.BuildParticleSystem(color);

        indicatorObject.SetActive(true);
        return indicator;
    }

    private void BuildParticleSystem(Color color)
    {
        particles = gameObject.AddComponent<ParticleSystem>();
        ConfigureMain(color);
        ConfigureEmissionShape();
        ConfigureShimmer();
        ConfigureFadeAndShrink();
        ConfigureRenderer();
    }

    private void ConfigureMain(Color color)
    {
        var main = particles.main;
        main.loop = true;
        main.duration = 1f;
        main.playOnAwake = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.7f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(bodyRadius * 0.12f, bodyRadius * 0.24f);
        main.startColor = color;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.maxParticles = 300;
    }

    private void ConfigureEmissionShape()
    {
        var emission = particles.emission;
        emission.rateOverTime = IsStabRing ? 120f : 160f;

        var shape = particles.shape;
        shape.enabled = true;
        if (IsStabRing)
        {
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = bodyRadius * 0.55f;
            shape.radiusThickness = 0f;
            shape.arc = 360f;
        }
        else
        {
            shape.shapeType = ParticleSystemShapeType.SingleSidedEdge;
            shape.radius = bodyRadius * 0.8f;
        }
    }

    private void ConfigureShimmer()
    {
        var velocity = particles.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.Local;
        float shimmerSpeed = bodyRadius * 0.1f;
        velocity.x = new ParticleSystem.MinMaxCurve(-shimmerSpeed, shimmerSpeed);
        velocity.y = new ParticleSystem.MinMaxCurve(-shimmerSpeed, shimmerSpeed);
        velocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);
    }

    private void ConfigureFadeAndShrink()
    {
        var colorOverLifetime = particles.colorOverLifetime;
        colorOverLifetime.enabled = true;
        var fadeInOut = new Gradient();
        fadeInOut.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
        colorOverLifetime.color = fadeInOut;

        var sizeOverLifetime = particles.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));
    }

    private void ConfigureRenderer()
    {
        var particleRenderer = GetComponent<ParticleSystemRenderer>();
        particleRenderer.renderMode = ParticleSystemRenderMode.Billboard;
        particleRenderer.sharedMaterial = Material;
        particleRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        particleRenderer.receiveShadows = false;
    }

    private void LateUpdate()
    {
        if (viewCamera == null) viewCamera = Camera.main;
        if (viewCamera == null || body == null) return;

        Vector3 bodyCenter = body.bounds.center;
        Vector3 toCamera = (viewCamera.transform.position - bodyCenter).normalized;
        // In front of the body so it isn't hidden inside it, and rolled so the line matches the slash on screen.
        transform.position = bodyCenter + toCamera * bodyRadius * 1.05f;
        float rollDegrees = Mathf.Atan2(screenDirection.y, screenDirection.x) * Mathf.Rad2Deg;
        transform.rotation = Quaternion.LookRotation(-toCamera, viewCamera.transform.up) * Quaternion.Euler(0f, 0f, rollDegrees);
    }

    public void Burst()
    {
        if (hasBurst || particles == null) return;
        hasBurst = true;

        var emission = particles.emission;
        emission.enabled = false;

        var emitParams = new ParticleSystem.EmitParams { startLifetime = 0.45f, applyShapeToPosition = true };
        for (int i = 0; i < 40; i++)
        {
            Vector2 outward = IsStabRing
                ? Random.insideUnitCircle.normalized
                : new Vector2(Random.value < 0.5f ? -1f : 1f, Random.Range(-0.3f, 0.3f));
            emitParams.velocity = new Vector3(outward.x, outward.y, 0f) * bodyRadius * Random.Range(3f, 7f);
            emitParams.startSize = bodyRadius * Random.Range(0.1f, 0.2f);
            particles.Emit(emitParams, 1);
        }
    }
}
