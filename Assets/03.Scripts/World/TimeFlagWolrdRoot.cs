using UnityEngine;

public sealed class TimeFlagWolrdRoot : MonoBehaviour
{
    [SerializeField] private TimeFlag timeFlag; // 이 루트가 나타내는 시점

    public TimeFlag TimeFlag => timeFlag;

    public void SetWorldActive(bool isActive)
    {
        gameObject.SetActive(isActive);
    }
}
