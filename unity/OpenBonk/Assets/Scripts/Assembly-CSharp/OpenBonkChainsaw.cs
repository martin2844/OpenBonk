using Assets.Scripts.Actors;
using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Game.Combat.EnemyDebuffs;
using Assets.Scripts.Inventory__Items__Pickups.Weapons;
using Assets.Scripts.Objects.Pooling;
using UnityEngine;

// The "chainsaw" weapon effect: the Sword's sweep in front of the player
// (ProjectileMelee) with the mod's color and sound. Each enemy it hits gets
// Bloodmark stacks and a burst of the game's own blood effect.
internal sealed class OpenBonkChainsaw : MonoBehaviour
{
    private const int MaxSplashesPerFrame = 3;
    private static int splashFrame = -1, splashes;

    internal static bool Is(WeaponBase weapon, out OpenBonkLuaWeaponData data)
    {
        data = weapon != null ? weapon.weaponData as OpenBonkLuaWeaponData : null;
        if (data != null && data.effect == "chainsaw") return true;
        data = null;
        return false;
    }

    // Attack pools are per weapon ID, so these sweeps belong to the chainsaw
    // alone; this marker component means each one is restyled only once.
    internal static void Dress(GameObject sweep, OpenBonkLuaWeaponData data)
    {
        if (sweep == null || sweep.GetComponent<OpenBonkChainsaw>() != null) return;
        sweep.AddComponent<OpenBonkChainsaw>();
        if (data.hasSwingColor)
            foreach (var particles in sweep.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = particles.main;
                main.startColor = data.swingColor;
            }
        if (data.swingSound == null) return;
        foreach (var sfx in sweep.GetComponentsInChildren<RandomSfx>(true))
        {
            sfx.sounds = new[] { data.swingSound };
            sfx.minPitch = .95f;
            sfx.maxPitch = 1.05f;
            // This first activation has already started the sword's sound.
            sfx.Stop();
            sfx.Play();
        }
    }

    internal static void Hit(OpenBonkLuaWeaponData data, Enemy enemy, DamageContainer dc)
    {
        if (enemy == null) return;
        if (data.bloodmarkStacks > 0 && !enemy.IsDeadOrDyingNextFrame())
        {
            // One line per session confirms that stacks build up on a target.
            if (!loggedStacks && enemy.debuffs.TryGetValue(EDebuff.Bloodmark, out var mark) && mark.GetStacks() >= 2)
            {
                loggedStacks = true;
                Debug.Log("Chainsaw Bloodmark: " + mark.GetStacks() + " stacks on one enemy");
            }
            enemy.AddDebuff(EDebuff.Bloodmark, dc, data.bloodmarkDuration, data.bloodmarkStacks);
        }
        Splash(enemy.GetCenterPosition());
    }

    private static bool loggedStacks;

    private static void Splash(Vector3 position)
    {
        if (splashFrame != Time.frameCount) { splashFrame = Time.frameCount; splashes = 0; }
        if (++splashes > MaxSplashesPerFrame) return;
        var pool = PoolManager.Instance != null ? PoolManager.Instance.bloodmarkPool : null;
        if (pool == null) return;
        GameObject blood = pool.Get();
        if (blood == null) return;
        blood.SetActive(true);
        blood.transform.position = position;
    }
}
