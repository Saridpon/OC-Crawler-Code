using System;
using UnityEngine;

// Picture and explanation of every status shown above a unit's head. Presentation only.
[CreateAssetMenu(fileName = "StatusIcons", menuName = "Combat/Status Icons")]
public class StatusIconData : ScriptableObject
{
    [Serializable]
    public class Entry
    {
        [Tooltip("The name used by the code and the plain text shown without a picture. Do not change it.")]
        public string tag;
        [Tooltip("Heading of the hover info.")]
        public string title;
        [Tooltip("Leave empty to show the tag as plain text.")]
        public Sprite icon;
        [Tooltip("{value} becomes the current strength of the status.")]
        [TextArea(2, 6)] public string info;

        public string Info(int value) => (info ?? "").Replace("{value}", value.ToString());
    }

    public Entry[] statuses = Array.Empty<Entry>();

    public Entry Find(string tag) => Array.Find(statuses, s => s.tag == tag);
}
