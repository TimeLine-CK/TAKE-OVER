using UnityEngine;

public class DeadZone : MonoBehaviour
{
    /// <summary>
    /// 카트는 시작 위치로 복원하고 플레이어와 적은 체력을 0으로 만든다.
    /// </summary>
    private void OnTriggerEnter2D(Collider2D collision)
    {
        GameObject enteringObject = collision.gameObject;

        if (collision.attachedRigidbody != null)
        {
            enteringObject = collision.attachedRigidbody.gameObject;
        }

        RollingCarrier carrier = enteringObject.GetComponentInParent<RollingCarrier>();
        if (carrier != null)
        {
            foreach (CartRespawner cartRespawner in carrier.GetComponentsInChildren<CartRespawner>(true))
            {
                if (cartRespawner.Carrier == carrier)
                {
                    cartRespawner.Respawn();
                    return;
                }
            }
        }

        UltravioletLight ultraviolet = enteringObject.GetComponentInChildren<UltravioletLight>(true);
        if (ultraviolet != null)
        {
            ultraviolet.RespawnCart();
            return;
        }

        if (!enteringObject.CompareTag("Player") && enteringObject.GetComponent<RobotEnemy>() == null
            && enteringObject.GetComponent<TurretController>() == null)
        {
            return;
        }

        Health playerHealth = enteringObject.GetComponent<Health>();

        if (playerHealth == null)
        {
            return;
        }

        playerHealth.TakeDamage(int.MaxValue, DamageSource.Environment);
    }
}
