using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

// Apply the project's Android terrain-reference preparation to the WebGL
// build's scene copy, leaving the user's source scene unchanged.
public sealed class OpenBonkWebSceneRepair : IProcessSceneWithReport
{
    public static int PreparedGenerators;
    public int callbackOrder => 0;

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (report == null || report.summary.platform != BuildTarget.WebGL) return;
        foreach (var root in scene.GetRootGameObjects())
        foreach (var generator in root.GetComponentsInChildren<ProceduralTileGeneration>(true))
        {
            generator.stairsMesh = Tile("StairMesh");
            generator.flatTile = Tile("TileGround");
            generator.slopeTile = Tile("TileSlope");
            generator.ceilingTile = Tile("TileCeiling");
            generator.wallFlat = Tile("TileWall");
            generator.wallLeftUp = Tile("TileWallSlopeLeftUp");
            generator.wallLeftDown = Tile("TileWallSlopeLeftDown");
            generator.wallLeftCross = Tile("TileWallSlopeLeftDownCross");
            PreparedGenerators++;
            Debug.Log("Web terrain references prepared: " + scene.name);
        }
    }

    private static GameObject Tile(string name)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameObject/" + name + ".prefab");
        if (prefab == null) throw new BuildFailedException("Missing terrain prefab: " + name);
        foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
            if (filter.sharedMesh != null && !filter.sharedMesh.isReadable)
                throw new BuildFailedException("Terrain mesh must be readable: " + AssetDatabase.GetAssetPath(filter.sharedMesh));
        return prefab;
    }
}
