using UnityEngine;
public sealed class PersistentPuzzlePose : MonoBehaviour
{
    public string StateId;
    private bool started;

    private void Awake()
    {
        if (string.IsNullOrWhiteSpace(StateId))
        {
            StateId = gameObject.scene.path + "/" + name;
        }
    }

    private void Start()
    {
        started = true;
        if (!StageProgress.Poses.TryGetValue(StateId, out Pose pose))
        {
            return;
        }

        if (TryGetComponent<RollingCarrier>(out _) && pose.position.y < transform.position.y - 40f)
        {
            StageProgress.Poses.Remove(StateId);
            return;
        }

        transform.SetPositionAndRotation(pose.position, pose.rotation);
        if (TryGetComponent(out Rigidbody2D body))
        {
            body.position = pose.position;
            body.rotation = pose.rotation.eulerAngles.z;
        }

        Physics2D.SyncTransforms();
    }

    private void LateUpdate()
    {
        Save();
    }

    private void OnDisable()
    {
        Save();
    }

    private void Save()
    {
        if (started)
        {
            StageProgress.Poses[StateId] = new Pose(transform.position, transform.rotation);
        }
    }
}
