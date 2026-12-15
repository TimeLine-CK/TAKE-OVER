using UnityEngine;
public sealed class BatteryProgressTarget : MonoBehaviour
{
    public string[] RequiredBatteryIds;
    public GameObject[] Targets;

    private void OnEnable()
    {
        StageProgress.Changed += Refresh;
        Refresh();
    }

    private void OnDisable()
    {
        StageProgress.Changed -= Refresh;
    }

    private void Refresh()
    {
        bool ready = StageProgress.AllCharged(RequiredBatteryIds);
        if (Targets == null)
        {
            return;
        }

        foreach (var target in Targets)
        {
            if (target != null && target != gameObject)
            {
                target.SetActive(ready);
            }
        }
    }
}
