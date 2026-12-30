using System;
using System.IO;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;
using UnityEngine.Localization.Tables;

public static class OpenBonkWebRuntimeRepair
{
    [MenuItem("OpenBonk/Repair localization and build WebGL")]
    public static void RepairAndBuild()
    {
        if (!File.Exists(Path.Combine(Application.dataPath, "../.openbonk-workspace.json")))
            throw new InvalidOperationException("Use the isolated OpenBonk workspace.");
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
            throw new InvalidOperationException("Select WebGL before repairing this isolated project.");
        var settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
        settings.BuildAddressablesWithPlayerBuild = AddressableAssetSettings.PlayerBuildOption.BuildWithPlayer;
        var sharedGroup = Group(settings, "Localization-Assets-Shared");
        int sharedCount = 0, tableCount = 0;
        foreach (var path in Directory.GetFiles("Assets/Localization/String Tables", "*.asset"))
        {
            var unityPath = path.Replace('\\', '/');
            var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(unityPath);
            string guid = AssetDatabase.AssetPathToGUID(unityPath);
            if (asset is SharedTableData shared)
            {
                if (shared.TableCollectionNameGuid.ToString("N") != guid)
                    throw new InvalidOperationException("Shared table GUID mismatch: " + unityPath);
                var entry = settings.CreateOrMoveEntry(guid, sharedGroup, false, false);
                entry.address = shared.TableCollectionName + " Shared Data";
                EditorUtility.SetDirty(sharedGroup);
                sharedCount++;
            }
            else if (asset is StringTable table)
            {
                if (table.SharedData == null || table.Count == 0)
                    throw new InvalidOperationException("Missing or empty table: " + unityPath);
                var code = table.LocaleIdentifier.Code;
                var label = "Locale-" + code;
                var group = Group(settings, "Localization-String-Tables-" + code);
                settings.AddLabel(label);
                var entry = settings.CreateOrMoveEntry(guid, group, false, false);
                entry.address = table.SharedData.TableCollectionName + "_" + code;
                entry.SetLabel(label, true, true, false);
                EditorUtility.SetDirty(group);
                tableCount++;
            }
            else throw new InvalidOperationException("Unrecognized localization asset: " + unityPath);
        }
        if (sharedCount != 51 || tableCount != 867)
            throw new InvalidOperationException("Unexpected localization inventory: " + sharedCount + "/" + tableCount);
        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssets();
        Debug.Log("Web localization registered: " + sharedCount + " collections, " + tableCount + " tables.");
        OpenBonkWebMenu.BuildLocal();
    }

    static AddressableAssetGroup Group(AddressableAssetSettings settings, string name)
    {
        var group = settings.FindGroup(name);
        if (group == null)
            group = settings.CreateGroup(name, false, false, true, null,
                typeof(BundledAssetGroupSchema), typeof(ContentUpdateGroupSchema));
        var schema = group.GetSchema<BundledAssetGroupSchema>();
        schema.IncludeInBuild = true;
        schema.IncludeGUIDInCatalog = true;
        schema.IncludeAddressInCatalog = true;
        schema.IncludeLabelsInCatalog = true;
        schema.BuildPath.SetVariableByName(settings, AddressableAssetSettings.kLocalBuildPath);
        schema.LoadPath.SetVariableByName(settings, AddressableAssetSettings.kLocalLoadPath);
        EditorUtility.SetDirty(schema);
        return group;
    }
}
