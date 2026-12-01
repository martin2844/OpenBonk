using Assets.Scripts.Actors.Player;
using UnityEngine;

// Price rules from a mod character's passive. They are read from the current
// player's passive on every call, so a menu preview or an earlier run can never
// leave them switched on.
public static class OpenBonkEconomy
{
    private static OpenBonkLevelPassiveData Passive()
    {
        var player = MyPlayer.Instance;
        return player != null && player.inventory != null && player.inventory.passiveAbility is OpenBonkLevelPassive passive ? passive.Data : null;
    }

    // The starting price stays the same; every increase on top of it shrinks
    // by the passive's reduction.
    public static float Increase(float price, float startingPrice)
    {
        var passive = Passive();
        return passive == null ? price : Scale(price, startingPrice, passive.priceIncreaseReduction);
    }

    public static float Scale(float price, float startingPrice, float reduction)
    {
        if (!(reduction > 0f) || price <= startingPrice) return price;
        return startingPrice + (price - startingPrice) * (1f - Mathf.Min(reduction, 1f));
    }

    public static bool CreditCardsRaisePrices()
    {
        var passive = Passive();
        return passive == null || !passive.ignoreCreditCardPrices;
    }
}
