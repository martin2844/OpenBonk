using System;
using Assets.Scripts.Managers;
using Assets.Scripts.Game.MapGeneration;
using Assets.Scripts.Saves___Serialization.Progression.Stats;
using UnityEngine;

internal static class OpenBonkMapScannerLimits
{
    public static OpenBonkMapScanner.Limits Read()
    {
        var map=MapController.currentMap;var stage=MapController.currentStage;
        var placer=UnityEngine.Object.FindObjectOfType<RandomObjectPlacer>();
        if(map==null||stage==null||placer==null)return null;
        var result=new OpenBonkMapScanner.Limits { shrineSlots=Math.Max(0,(int)(SpawnInteractables.numShrines*map.numShrinesMultiplier)) };
        foreach(var prefab in map.shrines){
            if(MyStats.GetStat(EMyStat.runs.ToString())<=2f&&prefab.GetComponentInChildren<InteractableShrineCursed>()!=null)continue;
            var counts=Counts(prefab);
            // Unknown multi-interactable shrine prefabs cannot use a one-slot bound.
            int total=0;foreach(int count in counts)total+=count;if(total>1)return null;
            for(int i=1;i<6;i++)if(counts[i]>0)result.shrine[i]=true;
        }
        Add(result,placer.chargeShrineSpawns,map.numShrinesPotsAndOtherMultiplier);
        Add(result,placer.greedShrineSpawns,map.numShrinesPotsAndOtherMultiplier);
        foreach(var item in map.randomObjectsOverride.Length==0?placer.randomObjects:map.randomObjectsOverride)Add(result,item,map.numShrinesPotsAndOtherMultiplier);
        foreach(var item in stage.randomMapObjects)Add(result,item,1);
        // Tile decorations are not part of the shared shrine pool. If a changed
        // asset puts tracked interactables there, decline to guess its limit.
        if(stage.stageTilePrefabs!=null){
            foreach(var prefab in stage.stageTilePrefabs.flatTilePrefabs)foreach(int count in Counts(prefab))if(count>0)return null;
            foreach(var prefab in stage.stageTilePrefabs.mapSpecificTilesPrefabs)foreach(int count in Counts(prefab))if(count>0)return null;
        }
        for(int i=0;i<6;i++)result.maximum[i]=result.extra[i]+(result.shrine[i]?result.shrineSlots:0);
        return result;
    }
    private static void Add(OpenBonkMapScanner.Limits limit,RandomMapObject source,float multiplier)
    {
        if(source==null||source.prefabs==null)return;
        int amount=Math.Max(0,Mathf.RoundToInt((source.maxAmount==0?source.amount:source.maxAmount)*multiplier));
        var upper=new int[6];foreach(var prefab in source.prefabs){var counts=Counts(prefab);for(int i=0;i<6;i++)upper[i]=Math.Max(upper[i],counts[i]);}
        for(int i=0;i<6;i++)limit.extra[i]+=amount*upper[i];
    }
    private static int[] Counts(GameObject prefab)
    {
        var counts=new int[6];if(prefab==null)return counts;
        foreach(var item in prefab.GetComponentsInChildren<BaseInteractable>(true))if(item.ShowInDebug()){
            int key=Array.IndexOf(OpenBonkMapScanner.Keys,item.GetDebugName());if(key>=0)counts[key]++;
        }
        return counts;
    }
}
