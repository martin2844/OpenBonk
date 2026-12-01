-- President's chainsaw: every third swing revs the engine for extra damage.
-- The host supplies the weapon level and applies the returned multiplier to
-- the weapon's own damage before the normal player, item and critical math.
local swings = 0
return {
    attack = function(level)
        swings = swings + 1
        if swings % 3 == 0 then return 1.5 end
        return 1.0
    end
}
