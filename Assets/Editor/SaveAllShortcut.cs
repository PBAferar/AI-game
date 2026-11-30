using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.ShortcutManagement;
using UnityEngine;

namespace ParcelEscape.EditorTools
{
    /// <summary>
    /// One key to save everything before a commit: open scenes + project assets and settings (File > Save Project).
    /// Bound to Ctrl+Shift+S in the "ParcelEscape" shortcut profile (Save As is unbound there).
    /// </summary>
    public static class SaveAllShortcut
    {
        private const string MenuPath = "File/Save Scene And Project";

        [MenuItem(MenuPath, priority = 175)]
        [Shortcut("Parcel Escape/Save Scene And Project", KeyCode.S, ShortcutModifiers.Action | ShortcutModifiers.Shift)]
        public static void SaveAll()
        {
            bool scenesSaved = EditorSceneManager.SaveOpenScenes();
            EditorApplication.ExecuteMenuItem("File/Save Project");
            AssetDatabase.SaveAssets();
            Debug.Log(scenesSaved ? "Saved: scenes + project." : "Project saved, scene save was cancelled.");
        }
    }
}
