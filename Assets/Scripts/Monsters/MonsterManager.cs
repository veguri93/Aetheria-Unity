using System.Collections.Generic;
using UnityEngine;

public class MonsterManager : MonoBehaviour
{
    public static MonsterManager Instance { get; private set; }

    private readonly Dictionary<int, Monster> _monsters = new();

    private void Awake()
    {
        Instance = this;
    }

    public void AddMonster(Monster monster)
    {
        if (monster == null)
            return;

        if (_monsters.TryGetValue(monster.ObjectId,out var old) && old!=monster)
            CombatSession.Current?.Removed("M",monster.ObjectId);
        _monsters[monster.ObjectId] = monster;
    }
    public bool RemoveMonster(
    int objectId,
    out Monster monster)
    {
        if (_monsters.ContainsKey(objectId)) CombatSession.Current?.Removed("M",objectId);
        return _monsters.Remove(
            objectId,
            out monster);
    }

    public bool TryGetMonster(
        int objectId,
        out Monster monster)
    {
        return _monsters.TryGetValue(
            objectId,
            out monster);
    }
}
