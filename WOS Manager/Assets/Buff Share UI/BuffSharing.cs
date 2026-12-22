using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class BuffSharing : MonoBehaviour
{
    [SerializeField] private Transform controls;
    [SerializeField] private Transform clearSelected;
    [SerializeField] private GameObject emptyPrefab;
    [SerializeField] private GameObject selectedPrefab;
    private readonly List<GameObject> rows = new List<GameObject>();
    private List<string> ids;
    private Button remove;
    private int week;
    private const int DefaultCount = 6;

    // Only the picker destination is transient. SQLite owns the ordered draft.
    private static int pickingWeek;
    private static int pickingIndex;

    private void Start()
    {
        foreach (Transform child in transform)
            if (child != controls && child != clearSelected && child.TryGetComponent<Button>(out _))
                rows.Add(child.gameObject);
        clearSelected.GetComponent<Button>().onClick.AddListener(() =>
        {
            if (MenuButtons.Blocked) return;
            MenuButtons.SuppressRepeat();
            Reload(clear: true);
        });
        remove = controls.Find("Remove selection").GetComponent<Button>();
        remove.onClick.AddListener(() => Resize(-1));
        controls.Find("Add selection").GetComponent<Button>().onClick.AddListener(() => Resize(1));
        Reload();
    }

    private void Update()
    {
        if (week != SQLitedatabase.CurrentWeek) Reload();
    }

    private void Reload(bool clear = false)
    {
        week = SQLitedatabase.CurrentWeek;
        using (var db = new SQLitedatabase())
        {
            ids = clear ? new List<string>() : db.LoadSlots(week);
            // Older drafts could repeat a player. Keep their first slot without shifting others.
            var seen = new HashSet<string>(StringComparer.Ordinal);
            bool needsSave = ids.Count == 0;
            for (int i = 0; i < ids.Count; i++)
                if (ids[i] != null && !seen.Add(ids[i]))
                {
                    ids[i] = null;
                    needsSave = true;
                }
            if (ids.Count == 0)
                ids.AddRange(new string[DefaultCount]);
            if (needsSave)
                db.SaveSlots(week, ids);
            foreach (var row in rows)
            {
                row.SetActive(false);
                Destroy(row);
            }
            rows.Clear();
            for (int i = 0; i < ids.Count; i++)
                AddRow(i, ids[i] == null ? null : db.GetPlayer(ids[i]));
        }
        remove.interactable = ids.Count > 1;
    }

    public static string FormatWeekCount(PlayerEntry player, int currentWeek) =>
        player.LastBuffWeek == 0 ? "N/A" : Math.Max(0, currentWeek - player.LastBuffWeek - 1).ToString();

    private void AddRow(int index, PlayerEntry player)
    {
        var row = Instantiate(player == null ? emptyPrefab : selectedPrefab, transform, false);
        rows.Add(row);
        row.transform.SetSiblingIndex(controls.GetSiblingIndex());
        Button button;
        if (player == null) button = row.GetComponent<Button>();
        else
        {
            var nameLabel = row.transform.Find("PlayerName").GetComponent<TMP_Text>();
            nameLabel.richText = false;
            nameLabel.text = player.PlayerName;
            row.transform.Find("LabNum").GetComponent<TMP_Text>().text = player.Labyrint.ToString();
            row.transform.Find("Week count").GetComponent<TMP_Text>().text = FormatWeekCount(player, week);
            button = row.transform.Find("Swap Player").GetComponent<Button>();
        }
        button.onClick.AddListener(() =>
        {
            if (MenuButtons.Blocked) return;
            if (week != SQLitedatabase.CurrentWeek) { Reload(); return; }
            pickingWeek = week;
            pickingIndex = index;
            MenuButtons.Navigate("Buff Player Selection");
        });
    }

    public static HashSet<string> OtherSelectedIds(SQLitedatabase db)
    {
        var slots = db.LoadSlots(pickingWeek);
        if (pickingIndex < slots.Count) slots.RemoveAt(pickingIndex);
        return new HashSet<string>(slots, StringComparer.Ordinal);
    }

    public static void Choose(SQLitedatabase db, string id)
    {
        if (MenuButtons.Blocked) return;
        var slots = db.LoadSlots(pickingWeek);
        if (pickingWeek == SQLitedatabase.CurrentWeek && pickingIndex < slots.Count)
        {
            slots[pickingIndex] = id;
            db.SaveSlots(pickingWeek, slots);
        }
        pickingWeek = 0;
        MenuButtons.Navigate("Buff Sharing");
    }

    private void Resize(int delta)
    {
        if (MenuButtons.Blocked) return;
        if (delta < 0 && ids.Count <= 1) return;
        MenuButtons.SuppressRepeat();
        var updated = new List<string>(ids);
        if (delta > 0) updated.Add(null);
        else updated.RemoveAt(updated.Count - 1);
        using (var db = new SQLitedatabase())
            if (!db.SaveSlots(week, updated)) { Reload(); return; }

        ids = updated;
        if (delta > 0) AddRow(ids.Count - 1, null);
        else
        {
            // Only generated rows are tracked; the controls never enter this list.
            var last = rows[rows.Count - 1];
            rows.RemoveAt(rows.Count - 1);
            last.SetActive(false);
            Destroy(last);
        }
        remove.interactable = ids.Count > 1;
    }

    public void SaveAndCopy()
    {
        if (MenuButtons.Blocked) return;
        MenuButtons.SuppressRepeat();
        var names = new List<string>();
        using (var db = new SQLitedatabase())
        {
            if (!db.SaveSlots(week, ids)) { Reload(); return; }
            foreach (string id in ids)
                if (id != null && db.GetPlayer(id) is PlayerEntry player)
                    names.Add(player.PlayerName);
        }
        GUIUtility.systemCopyBuffer = string.Join(", ", names);
    }
}
