using System;
using System.Reflection;
using System.Runtime.Serialization;
using Assets.Scripts.Actors.Player;
using Assets.Scripts.Inventory__Items__Pickups;
using Assets.Scripts.Inventory__Items__Pickups.AbilitiesPassive.Implementations;
using Assets.Scripts.Inventory__Items__Pickups.GoldAndMoney;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Inventory__Items__Pickups.Stats;
using Assets.Scripts.Inventory.Stats;
using Assets.Scripts.Managers;
using Assets.Scripts.Menu.Shop;
using Inventory__Items__Pickups.Xp_and_Levels;
using UnityEditor;
using UnityEngine;

// Price rules from a mod character's passive (OpenBonkEconomy): without one,
// chest, vendor, pot and reroll prices must match the original formulas.
public static class OpenBonkEconomyCheck
{
    static void Require(bool condition, string message) { if (!condition) throw new Exception("OpenBonkEconomyCheck: " + message); }

    static float RawChest(int n)
    {
        int increase = 35 * n;
        if (n > 10) increase += (n - 10) * 300;
        if (n > 20) increase += (n - 20) * 550;
        if (n > 30) increase += (n - 30) * 1200;
        // The original also counts from 30 chests in its last two tiers.
        if (n > 40) increase += (n - 30) * 2400;
        if (n > 50) increase += (n - 30) * 4500;
        return 30 * Mathf.Pow(1.22f, n) + increase;
    }

    static int Tool(int uses) => uses == 0 ? 0 : Mathf.RoundToInt(5f * Mathf.Pow(2f, uses - 1) + 15f * (uses - 1));

    public static void Run()
    {
        var root = new GameObject("economy test"); root.SetActive(false);
        var player = root.AddComponent<MyPlayer>(); MyPlayer.Instance = player; GameManager.Instance = root.AddComponent<GameManager>();
        var levelup = root.AddComponent<LevelupScreen>();
        var inventory = (PlayerInventory)FormatterServices.GetUninitializedObject(typeof(PlayerInventory)); player.inventory = inventory;
        inventory.characterData = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/MonoBehaviour/Fox.asset");
        inventory.tomeInventory = new TomeInventory(); inventory.itemInventory = new ItemInventory();
        inventory.statusEffects = new PlayerStatusEffects(); inventory.statInventory = new StatInventory();
        inventory.playerXp = new PlayerXp();
        var chests = typeof(MoneyUtility).GetField("chestsPurchased", BindingFlags.NonPublic | BindingFlags.Static);
        int savedIndex = MapController.index;
        var data = ScriptableObject.CreateInstance<OpenBonkLevelPassiveData>();
        data.stats = new EStat[0]; data.perLevel = new float[0]; data.priceIncreaseReduction = .2f; data.ignoreCreditCardPrices = true;
        try
        {
            inventory.playerStats = new PlayerStatsNew(inventory, true);
            float multiplier = PlayerStats.GetStat(EStat.ChestPriceMultiplier);

            // A vanilla passive keeps every original price.
            inventory.passiveAbility = new PassiveAbilityWarrior();
            Require(OpenBonkEconomy.CreditCardsRaisePrices(), "vanilla credit cards");
            for (int uses = 0; uses < 12; uses++) Require(levelup.GetShopToolPrice(uses) == Tool(uses), "vanilla reroll price " + uses);
            for (int n = 0; n < 45; n++)
            {
                chests.SetValue(null, n);
                Require(MoneyUtility.GetChestPrice() == Mathf.RoundToInt(RawChest(n) * multiplier), "vanilla chest price " + n);
                for (int stage = 0; stage < 3; stage++)
                {
                    MapController.index = stage;
                    Require(MoneyUtility.GetShadyguyPrice() == Mathf.RoundToInt(30 * Mathf.Pow(1.22f, n * .65f) * (stage + 1) * multiplier), "vanilla vendor price " + n);
                }
            }

            // President: the first price is unchanged and every increase is 20% smaller.
            var passive = new OpenBonkLevelPassive(data);
            inventory.passiveAbility = passive;
            Require(!OpenBonkEconomy.CreditCardsRaisePrices(), "credit cards still raise prices");
            Require(Mathf.Approximately(OpenBonkEconomy.Scale(130f, 30f, .2f), 110f) && OpenBonkEconomy.Scale(20f, 30f, .2f) == 20f && OpenBonkEconomy.Scale(130f, 30f, 0f) == 130f, "scale");
            for (int uses = 0; uses < 12; uses++)
                Require(levelup.GetShopToolPrice(uses) == Mathf.RoundToInt(.8f * (uses == 0 ? 0f : 5f * Mathf.Pow(2f, uses - 1) + 15f * (uses - 1))), "reroll price " + uses);
            for (int n = 0; n < 45; n++)
            {
                chests.SetValue(null, n);
                int expected = Mathf.RoundToInt((30f + .8f * (RawChest(n) - 30f)) * multiplier);
                Require(MoneyUtility.GetChestPrice() == expected, "chest price " + n + ": " + MoneyUtility.GetChestPrice() + " != " + expected);
                Require(n == 0 ? MoneyUtility.GetChestPrice() == Mathf.RoundToInt(30 * multiplier) : MoneyUtility.GetChestPrice() < Mathf.RoundToInt(RawChest(n) * multiplier), "chest price is not lower " + n);
                for (int stage = 0; stage < 3; stage++)
                {
                    MapController.index = stage;
                    float start = 30f * (stage + 1);
                    float price = 30 * Mathf.Pow(1.22f, n * .65f) * (stage + 1);
                    Require(MoneyUtility.GetShadyguyPrice() == Mathf.RoundToInt((start + .8f * (price - start)) * multiplier), "vendor price " + n + " stage " + stage);
                }
            }
            Debug.Log("OpenBonkEconomyCheck passed: original chest, vendor and reroll prices without the passive; 20% smaller increases and no credit card inflation with it");
        }
        finally
        {
            chests.SetValue(null, 0); MapController.index = savedIndex;
            inventory.playerStats?.OnDestroy(); inventory.statusEffects.OnDestroy(); inventory.itemInventory.Cleanup();
            UnityEngine.Object.DestroyImmediate(data); UnityEngine.Object.DestroyImmediate(root); MyPlayer.Instance = null; GameManager.Instance = null;
        }
    }
}
