using UnityEngine;

public class OrphFollow : MonoBehaviour
{
    public Transform target;
    public Vector3 offset;
    [SerializeField] private LayerMask groundLayer = 1 << 7;

    private bool follow = true;
    private float heightAboveGround;
    private bool hasHeightAboveGround;
    private Vector3 lastGroundPoint;
    private float groundRisePerUnit;
    private bool hasGround;

    private void Update()
    {
        if (!follow) return;

        Vector3 desired = new Vector3(0, target.position.y, target.position.z) + offset;
        // Height comes from the ground under Orpheus, not the player's height, so he stays grounded
        // when the player hops or gets launched.
        if (TryGetGroundHeight(desired, out float groundHeight))
        {
            if (!hasHeightAboveGround)
            {
                heightAboveGround = desired.y - groundHeight;
                hasHeightAboveGround = true;
            }
            desired.y = groundHeight + heightAboveGround;
        }
        transform.position = desired;
    }

    private bool TryGetGroundHeight(Vector3 position, out float groundHeight)
    {
        Vector3 rayStart = new Vector3(position.x, position.y + 200f, position.z);
        if (Physics.Raycast(rayStart, Vector3.down, out RaycastHit hit, 1000f, groundLayer, QueryTriggerInteraction.Ignore))
        {
            if (hasGround && Mathf.Abs(hit.point.z - lastGroundPoint.z) > 0.5f)
                groundRisePerUnit = (hit.point.y - lastGroundPoint.y) / (hit.point.z - lastGroundPoint.z);
            lastGroundPoint = hit.point;
            hasGround = true;
            groundHeight = hit.point.y;
            return true;
        }

        // Past the end of the track there's no ground, so continue the slope he was running on.
        groundHeight = lastGroundPoint.y + (position.z - lastGroundPoint.z) * groundRisePerUnit;
        return hasGround;
    }

    public void StopFollow()
    {
        follow = false;
    }
}
