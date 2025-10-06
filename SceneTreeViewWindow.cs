// Place this script in an 'Editor' folder.

using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;


public class SceneTreeViewWindow : EditorWindow
{
    // Use a unique key for session state saving
    private const string SessionStateKey = "SceneTreeViewWindowState";

    [SerializeField] private TreeViewState<int> _treeViewState;
    private SceneTreeView _sceneTreeView;
    private SearchField _searchField;

    [MenuItem("Tools/Scene Tree View")]
    public static void ShowWindow()
    {
        // Get existing open window or if none, make a new one.
        var window = GetWindow<SceneTreeViewWindow>();
        window.titleContent = new GUIContent("Scene Tree", EditorGUIUtility.FindTexture("SceneAsset Icon"));
        window.Show();
    }

    private void OnEnable()
    {
        // Attempt to load the saved state
        var stateJson = SessionState.GetString(SessionStateKey, "");
        if (!string.IsNullOrEmpty(stateJson))
        {
            JsonUtility.FromJsonOverwrite(stateJson, this);
        }

        // Ensure TreeViewState is initialized
        _treeViewState ??= new TreeViewState<int>();

        _sceneTreeView = new SceneTreeView(_treeViewState);
        _searchField = new SearchField();
        _searchField.downOrUpArrowKeyPressed += _sceneTreeView.SetFocusAndEnsureSelectedItem;
    }

    private void OnDisable()
    {
        // Save the current state when the window is closed or disabled
        var stateJson = JsonUtility.ToJson(this);
        SessionState.SetString(SessionStateKey, stateJson);
    }

    private void OnGUI()
    {
        // Main vertical layout
        EditorGUILayout.BeginVertical();

        // Search bar and refresh button
        DrawToolbar();

        // The TreeView itself
        DrawTreeView();

        EditorGUILayout.EndVertical();
    }

    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

        // Search field
        _sceneTreeView.searchString = _searchField.OnToolbarGUI(_sceneTreeView.searchString);

        // Flexible space to push the refresh button to the right
        GUILayout.FlexibleSpace();

        // Refresh button
        if (GUILayout.Button(new GUIContent("Refresh", "Reload the tree from disk"), EditorStyles.toolbarButton))
        {
            _sceneTreeView.Reload();
        }

        EditorGUILayout.EndHorizontal();
    }

    private void DrawTreeView()
    {
        // Get a flexible rect for the tree view
        Rect viewRect = GUILayoutUtility.GetRect(0, 10000, 0, 10000); // min/max width and height
        _sceneTreeView.OnGUI(viewRect);
    }
}

