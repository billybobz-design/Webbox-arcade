using UnityEditor;
using UnityEngine.UIElements;

namespace Webbox.Training
{
    internal static class FighterSelectEditor
    {
        private const string LayoutPath = "Assets/Training/UI/FighterSelect.uxml";

        [MenuItem("Tools/Webbox/Open Fighter Select UI")]
        private static void OpenLayout()
        {
            var layout = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(LayoutPath);
            if (layout == null)
            {
                EditorUtility.DisplayDialog("Fighter Select UI", $"Unity couldn't find {LayoutPath}.", "OK");
                return;
            }

            AssetDatabase.OpenAsset(layout);
        }
    }
}
