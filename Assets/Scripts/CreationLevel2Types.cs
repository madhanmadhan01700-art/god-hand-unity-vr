using System;
using System.Collections.Generic;
using UnityEngine;

public enum CreationCreatureKind
{
    Human,
    Dog,
    Cat,
    Cow,
    Goat,
    Bird,
    Fish
}

[Serializable]
public sealed class CreationLevel2CreatureConfig
{
    public CreationCreatureKind kind;
    public GameObject seedPrefab;
    public GameObject creaturePrefab;
    public CreationLevel2Socket placementZone;
    public int initialTargetCount = 1;
    public Vector3 seedRackLocalPosition;
    public Vector3 creatureSpawnLocalPosition;
    public Vector3 creatureSpawnOffset = Vector3.right;
    public Vector3 creatureScale = Vector3.one;
    public Vector3 creatureEulerAngles;
}

[Serializable]
public sealed class CreationLevel2TargetState
{
    public CreationCreatureKind kind;
    public int targetCount;
}

[Serializable]
public sealed class CreationLevel2CreatureState
{
    public string objectId;
    public string sourceSeedId;
    public CreationCreatureKind kind;
    public Vector3 localPosition;
    public Quaternion localRotation = Quaternion.identity;
    public Vector3 localScale = Vector3.one;
}

[Serializable]
public sealed class CreationLevel2WorldState
{
    public int formatVersion = 1;
    public string sourceScene = "CreationLevel2";
    public List<int> placedKinds = new List<int>();
    public List<CreationLevel2TargetState> targets = new List<CreationLevel2TargetState>();
    public List<CreationLevel2CreatureState> creatures = new List<CreationLevel2CreatureState>();
}
