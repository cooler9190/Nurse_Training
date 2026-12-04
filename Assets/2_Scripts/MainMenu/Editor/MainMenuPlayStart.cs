using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Makes Play in the editor start at the main menu whichever scene is open, as a built game does
[InitializeOnLoad]
public static class MainMenuPlayStart
{
    const string MenuScenePath = "Assets/1_Scenes/MainMenu.unity";
    const string ToggleItem = "Tools/Nurse Training/Play From Main Menu";
    const string PrefKey = "NurseTraining.PlayFromMainMenu";

    static bool Enabled
    {
        get => EditorPrefs.GetBool(PrefKey, true);
        set => EditorPrefs.SetBool(PrefKey, value);
    }

    static MainMenuPlayStart()
    {
        Apply();
    }

    [MenuItem(ToggleItem)]
    static void Toggle()
    {
        Enabled = !Enabled;
        Apply();
    }

    [MenuItem(ToggleItem, true)]
    static bool ToggleValidate()
    {
        Menu.SetChecked(ToggleItem, Enabled);
        return true;
    }

    static void Apply()
    {
        if (!Enabled)
        {
            EditorSceneManager.playModeStartScene = null;
            return;
        }

        SceneAsset menu = AssetDatabase.LoadAssetAtPath<SceneAsset>(MenuScenePath);
        if (menu == null)
        {
            Debug.LogWarning($"MainMenuPlayStart: {MenuScenePath} was not found, so Play starts from the open scene.");
            return;
        }

        EditorSceneManager.playModeStartScene = menu;
    }
}
