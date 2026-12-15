using System;
using UnityEngine;

[RequireComponent(typeof(BoxCollider2D))]
public sealed class MissionStageHooks : MonoBehaviour
{
    [field: SerializeField]
    public Health[] CartTargets { get; private set; }
    public static event Action<MissionStageHooks> ZoneEntered;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => ZoneEntered = null;

    private void OnTriggerEnter2D(Collider2D other)
    {
        GameObject entrant = other.attachedRigidbody != null ? other.attachedRigidbody.gameObject : other.gameObject;
        if (entrant.CompareTag("Player"))
        {
            ZoneEntered?.Invoke(this);
        }
    }
}
