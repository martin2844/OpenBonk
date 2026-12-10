# Map Scanner

Optional in-game map filtering inspired by [BonkScanner](https://github.com/ALuiell/BonkScanner). Independently implemented for OpenBonk; no BonkScanner source or artwork is included.

Requires OpenBonk **0.1.40-beta or newer**, containing the `map_scanner` hook. Older APKs do not support this package. The matching launcher includes the mod in Manage mods and its catalog, including offline. It starts disabled. Removing it is respected; the catalog can reinstall it.

Enable **Map Scanner** in Manage mods before launching the game. Start a Forest or Desert run, then open **Pause → Map Scanner** (controller: Right from the pause menu's first button).

- **Minimum counts:** enter the minimum you want for each interactable. `Any` means no requirement. All minima in one rule must pass. Selecting this tab activates count-based searching.
- **Advanced limits:** optional maximum counts, combined Moai + Shady Guy minimum, and additional named rules. Any enabled rule can match. Existing advanced limits are called out when these controls are collapsed.
- **Score search:** selecting this tab activates scoring instead of count rules. Set a score threshold, optional microwave minimum, shrine weights and microwave multipliers. Zero microwaves uses a neutral multiplier.
- **Search history:** set the attempt limit and inspect recent results. The active search mode is shown here. Each search starts fresh counters; at most 20 results are retained and five are shown.

The current map is shown separately from your requirements. Map-aware upper bounds come from the loaded spawn settings. Standard Forest/Desert have 14 shared shrine slots: Moais, Shady Guys, boss curses, magnet shrines and challenges compete for these slots. Nine Moais are possible but very rare; nine Moais plus nine Shady Guys are impossible. Microwaves normally have a separate upper bound of two. Unavailable shrine types are accounted for. The scanner rejects a search when every enabled count rule is impossible, or when the score target exceeds a conservative upper bound. Being within the bounds is not a guarantee of finding a match, and unknown/custom spawn arrangements do not receive guessed hard limits.

Choose **Search maps** and confirm. The current map is evaluated first. If it already matches, a dialog explains that no reroll was needed and offers guidance to play it or skip it. Blocked searches show the exact reason in a dismissible dialog, including impossible counts and shared shrine limits. Failed maps restart using the existing character/map/difficulty configuration. **Skip this map** skips the current map after confirmation. The scanner pauses on a match or limit, and **Play this map** resumes it. **Stop**, Back, app backgrounding, focus loss and controller disconnect suspend the search. If loading has already started, cancellation stops on the loaded map. A loading timeout stops automation.

Search is limited to the first stage of built-in Forest and Desert. Other maps and later stages permit inspection/configuration only. Settings are saved separately in `map-scanner-settings.json`; an active search is never resumed automatically after launching the app. Mod enablement follows the existing pre-run mod lifecycle.

Active searches skip portal animations, scene fades and the old inter-attempt delay, without changing your normal animation preferences. The search screen hides rejected maps. Counts still come from real terrain/interactable generation; this is not screen scraping or an offline approximation. Interactable registration gets multiple frames to complete before evaluation.

This selects generated maps. It does not recreate a map from its seed, predict future item offers, or offer offline seed search. Restarts use normal game paths and may affect progression; the launcher treats this as a gameplay mod for its existing Steam Cloud policy.

## Build and verification

Package with `python mods/tools/package_mod.py mods/map-scanner /path/to/map-scanner.zip`.

`tools/map-scanner-check/run.sh` runs the pure filter/scoring checks with Mono and Roslyn (set `OPENBONK_MONO` and `OPENBONK_CSC`). `MapScannerCheck.Run` adds Unity serialization and activation checks. `tools/unlock-mod-check/run.sh` covers launcher validation, package import and enable preferences.

Android lifecycle and visual checks must use a matching newly built host, not an old APK with only this ZIP installed.

Verified on a Xiaomi 22126RN91Y using the isolated `com.openbonk.mapscannertest` build: disabled-by-default installation, catalog listing, launcher enablement, six live spawn totals, attempt cap, unchanged run configuration, pause on match, skip-current-map, cancellation during loading, resume, and background cancellation. The normal pause-menu flow found a two-microwave map after five evaluations/four restarts. Targets, Scores, Session and confirmation screens were inspected on the device. Physical controller navigation still needs a Retroid check.

For repeatable device checks, launch the isolated test launcher with the boolean intent extra `openbonk_scanner_probe=true`, enable the mod normally, then press Play. Only the exact test application ID accepts this probe. Success is logged as `MapScannerProbe ALL PASS`; it restores the prior scanner settings afterward. Normal app launches do not run it.

Retroid Pocket 5: the same runtime probe passed. Android-injected gamepad events verified Start to pause, Right to select Map Scanner, A to open/switch tabs, and B to return to Pause. The UI was inspected at 1920×1080 with the built-in controller detected. This verifies the gamepad input path, not physical button actuation or analog-stick feel.

Fast-search Retroid benchmark: five generated Forest maps in 3.930 seconds (0.786 seconds per reroll), versus about 6.1 seconds per reroll with the earlier animated path. The probe passed six evaluations/five restarts, live spawn-count comparison after fast generation, configuration preservation, match/skip/cancel and resume. This is a short device sample; map, hardware and settings can affect throughput.

The simplified UI and generation-aware limits were verified on Retroid Pocket 5 on 2026-12-10. The device probe passed map-data bounds, rejection of impossible microwave and shared-shrine targets, acceptance of nine Moais, and the complete search lifecycle. Minimum counts, score search, history, advanced limits, the rare-target hint and disabled search buttons for a 9 + 9 target were visually checked. Prior settings were restored after the checks. The bounds policy has 35 automated assertions.

Search feedback and value editing were verified on Retroid Pocket 5 on 2026-12-10. Search buttons now remain actionable so invalid settings produce an explanation instead of silently disabling the action. The 9 Moai + 9 Shady Guy dialog correctly reports 18 required slots versus 14 available; an immediate match explains why no reroll occurred. Numeric edits update existing labels rather than rebuilding the panel. The device probe verifies preserved button instances and controller focus, error-dialog content and dismissal, and the complete search lifecycle (`ALL PASS`). Confirmation focus and both dialogs were also checked on screen. Prior settings were restored.
