using UnityEngine;

public class FinishFog : MonoBehaviour
{
    [SerializeField] private Transform player;
    [SerializeField] private Transform finish;
    [Tooltip("Fog starts building this far before the finish line.")]
    [SerializeField] private float startDistance = 200f;
    [Tooltip("Fog density right at the finish line (exponential squared).")]
    [SerializeField] private float densityAtFinish = 0.03f;
    [SerializeField] private Color fogColor = new Color(0.62f, 0.78f, 0.8f);

    private void OnEnable()
    {
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = fogColor;
    }

    private void Update()
    {
        if (player == null || finish == null) return;

        float distanceToFinish = Vector3.Distance(player.position, finish.position);
        float closeness = 1f - Mathf.Clamp01(distanceToFinish / startDistance);
        RenderSettings.fog = closeness > 0f;
        RenderSettings.fogDensity = densityAtFinish * closeness * closeness;
    }

    private void OnDisable()
    {
        RenderSettings.fog = false;
    }
}
