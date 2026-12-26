using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "CharacterDatabase", menuName = "Combat/Character Database")]
public class CharacterDatabase : ScriptableObject
{
    [Tooltip("Character Hall order. Empty and duplicate entries are ignored.")]
    public CharacterData[] characters = System.Array.Empty<CharacterData>();

    public IEnumerable<CharacterData> Members()
    {
        var seen = new HashSet<CharacterData>();
        foreach (var character in characters)
            if (character != null && seen.Add(character))
                yield return character;
    }
}
