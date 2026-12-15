using UnityEngine;

public class CartRespawner : MonoBehaviour
{
    [SerializeField] private Transform CartStartTransform;
    private RollingCarrier carrier;
    private Rigidbody2D cartBody;
    private Vector3 startPosition;
    private Quaternion startRotation;
    private Transform startPlatform;
    private Vector3 startPlatformOffset;

    internal RollingCarrier Carrier => carrier;

    private void Awake()
    {
        carrier = GetComponentInParent<RollingCarrier>();
        if (carrier == null)
        {
            return;
        }

        cartBody = carrier.GetComponent<Rigidbody2D>();
        startPosition = carrier.transform.position;
        startRotation = carrier.transform.rotation;
        MovingPlatform platform = carrier.FindStartPlatform(cartBody);
        if (platform != null)
        {
            startPlatform = platform.transform;
            startPlatformOffset = startPosition - startPlatform.position;
        }
    }

    public void Respawn()
    {
        if (carrier == null || cartBody == null)
        {
            return;
        }

        Transform cartTransform = carrier.transform;
        Vector3 position = startPlatform != null ? startPlatform.position + startPlatformOffset : startPosition;
        if (CartStartTransform != null && !CartStartTransform.IsChildOf(cartTransform))
        {
            position = CartStartTransform.position;
        }

        carrier.RestoreState();
        cartTransform.SetPositionAndRotation(position, startRotation);
        cartBody.position = position;
        cartBody.rotation = startRotation.eulerAngles.z;
        cartBody.linearVelocity = Vector2.zero;
        cartBody.angularVelocity = 0f;
        Physics2D.SyncTransforms();
    }

    /// <summary>
    /// 카트의 이동 상태를 초기화하고 시작 위치로 옮긴다.
    /// </summary>
    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (carrier != null)
        {
            return;
        }

        RollingCarrier cart = collision.GetComponentInParent<RollingCarrier>();
        if (cart == null || CartStartTransform == null
            || cart.gameObject.layer != LayerMask.NameToLayer("Transport"))
        {
            return;
        }

        cart.RestoreState();
        Rigidbody2D cartBody = cart.GetComponent<Rigidbody2D>();
        cartBody.position = CartStartTransform.position;
        cartBody.linearVelocity = Vector2.zero;
        cartBody.angularVelocity = 0f;
        Physics2D.SyncTransforms();
    }
}
