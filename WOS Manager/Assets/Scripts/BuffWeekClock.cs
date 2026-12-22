using UnityEngine;

// Opening the database applies missed weeks, even if the app was closed on Monday.
public sealed class BuffWeekClock : MonoBehaviour
{
    private int observedWeek;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        var clock = new GameObject("Buff Week Clock");
        DontDestroyOnLoad(clock);
        clock.AddComponent<BuffWeekClock>();
    }

    private void Start()
    {
        CheckWeek();
        InvokeRepeating(nameof(CheckWeek), 1f, 1f);
    }

    private void OnApplicationPause(bool paused)
    {
        if (!paused) CheckWeek();
    }

    private void CheckWeek()
    {
        int week = SQLitedatabase.CurrentWeek;
        if (observedWeek == week) return;
        using (var db = new SQLitedatabase())
            observedWeek = week;
    }
}
