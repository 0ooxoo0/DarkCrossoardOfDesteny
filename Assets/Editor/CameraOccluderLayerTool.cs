using UnityEditor;
using UnityEngine;

/// <summary>Помечает выделенные объекты слоем, который камера может растворять.</summary>
public static class CameraOccluderLayerTool
{
    private const string LayerName = "CameraOccluder";

    [MenuItem("Tools/Camera Occlusion/Assign Selected to CameraOccluder")]
    private static void AssignSelected()
    {
        int layer = LayerMask.NameToLayer(LayerName);
        if (layer < 0)
        {
            EditorUtility.DisplayDialog(
                "CameraOccluder",
                "Слой CameraOccluder не найден. Создайте его в Project Settings > Tags and Layers.",
                "ОК");
            return;
        }

        foreach (GameObject selected in Selection.gameObjects)
        {
            AssignRecursive(selected, layer);
        }
    }

    private static void AssignRecursive(GameObject target, int layer)
    {
        Undo.RecordObject(target, "Assign CameraOccluder layer");
        target.layer = layer;
        EditorUtility.SetDirty(target);

        foreach (Transform child in target.transform)
        {
            AssignRecursive(child.gameObject, layer);
        }
    }
}
