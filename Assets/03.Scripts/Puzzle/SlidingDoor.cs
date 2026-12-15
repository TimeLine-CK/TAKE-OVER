using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D))]
public sealed class SlidingDoor : MonoBehaviour
{
    [SerializeField, Min(0f)] private float openDistance = 5f; // 문이 위로 올라갈 거리
    [SerializeField, Min(0f)] private float moveSpeed = 2f; // 문이 이동하는 속도

    public bool IsOpen { get; private set; }

    private Rigidbody2D body;
    private Vector2 closedPosition;
    private bool armed;

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        body.bodyType = RigidbodyType2D.Kinematic;
        body.gravityScale = 0f;
        body.freezeRotation = true;
        int groundLayer = LayerMask.NameToLayer("Ground");
        if (groundLayer >= 0)
        {
            foreach (Collider2D collider in GetComponentsInChildren<Collider2D>(true))
            {
                if (!collider.isTrigger && collider.attachedRigidbody == body)
                {
                    collider.gameObject.layer = groundLayer;
                }
            }
        }

        closedPosition = body.position;
    }

    public void SetOpen(bool value)
    {
        if (value && !IsOpen && armed)
        {
            GameSfx.PlayAt(GameSfx.Cue.EN015_DoorRise, transform.position);
        }

        IsOpen = value;
    }

    private void FixedUpdate()
    {
        armed = true;
        Vector2 target = closedPosition;
        if (IsOpen)
        {
            target += Vector2.up * Mathf.Max(0f, openDistance);
        }

        body.MovePosition(Vector2.MoveTowards(body.position, target, Mathf.Max(0f, moveSpeed) * Time.fixedDeltaTime));
    }
}
