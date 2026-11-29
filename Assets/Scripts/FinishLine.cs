using UnityEngine;
using UnityEngine.Events;

public class FinishLine : MonoBehaviour
{
    public event UnityAction PlayerFinished = delegate {} ;
    private bool isFinished;
    private PlayerController player;
    private float previousDistancePastLine;
    private bool hasPreviousDistance;

    private void Start()
    {
        player = FindFirstObjectByType<PlayerController>();
    }

    // Triggers are not swept between physics steps, so at high speed (or mid-air) the player can skip
    // the thin trigger entirely. Checking for crossing the finish plane catches every pass.
    private void FixedUpdate()
    {
        if (isFinished || player == null) return;

        float distancePastLine = Vector3.Dot(player.transform.position - transform.position, transform.forward);
        if (hasPreviousDistance && previousDistancePastLine < 0f && distancePastLine >= 0f) Finish();
        previousDistancePastLine = distancePastLine;
        hasPreviousDistance = true;
    }

    void OnTriggerEnter(Collider other)
    {
        if (other.TryGetComponent(out PlayerController _)) Finish();
    }

    private void Finish()
    {
        if (isFinished) return;
        isFinished = true;
        PlayerFinished.Invoke();
        Debug.Log("Finished!");
    }
}
