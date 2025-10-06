using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

/// <summary>
/// The core TreeView implementation, optimized for performance and scalability.
/// </summary>
public class SceneTreeView : TreeView<int>
{
    // A static action to allow external classes (like an AssetPostprocessor)
    // to trigger a reload without a direct instance reference.
    public static System.Action OnRequestReload;

    // Cache the GUIStyle to avoid allocations in RowGUI.
    private static GUIStyle _importantLabelStyle;

    // Custom data for each item, now with cached values for performance.
    private class SceneTreeViewItem : TreeViewItem<int>
    {
        public string AssetPath { get; set; }
        public bool IsScene { get; set; }
        public bool IsImportant { get; set; }
        public Texture2D Icon { get; set; }
    }

    public SceneTreeView(TreeViewState<int> treeViewState) : base(treeViewState)
    {
        // Subscribe to the reload request when the view is created.
        OnRequestReload += Reload;
        Reload();
    }

    // Unsubscribe when the view is destroyed to prevent memory leaks.
    ~SceneTreeView()
    {
        OnRequestReload -= Reload;
    }

    protected override TreeViewItem<int> BuildRoot()
    {
        var root = new TreeViewItem<int> { id = 0, depth = -1, displayName = "Root" };
        var allItems = new List<TreeViewItem<int>>();
        int currentId = 1;

        // Use AssetDatabase.FindAssets for an extremely fast, indexed search.
        string[] sceneGUIDs = AssetDatabase.FindAssets("t:Scene");

        // Use a dictionary to track folder items so we don't create duplicates.
        var folderItems = new Dictionary<string, TreeViewItem<int>>();

        foreach (string guid in sceneGUIDs)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path)) continue;

            // Create the tree hierarchy for the current scene file.
            // Start from the parent directory of the scene file.
            string directoryPath = Path.GetDirectoryName(path);
            TreeViewItem<int> parent = GetOrCreateFolderItems(directoryPath, ref currentId, folderItems, allItems);

            // Create the scene item itself.
            var sceneItem = new SceneTreeViewItem
            {
                id = currentId++,
                displayName = Path.GetFileNameWithoutExtension(path),
                AssetPath = path,
                IsScene = true,
                IsImportant = GetIsImportantForPath(path),
                Icon = GetCachedIcon(path) // Cache the icon once during the build.
            };

            parent.AddChild(sceneItem);
        }

        // --- THIS IS THE FIX ---
        // Instead of checking for depth, we now correctly check for items that have no parent.
        // This ensures only the actual top-level folders are added to the root.
        foreach (var folder in folderItems.Values.Where(f => f.parent == null))
        {
            root.AddChild(folder);
        }

        SetupDepthsFromParentsAndChildren(root);
        return root;
    }

    /// <summary>
    /// Recursively creates and links parent folder items for a given path.
    /// </summary>
    private TreeViewItem<int> GetOrCreateFolderItems(string path, ref int currentId,
        Dictionary<string, TreeViewItem<int>> knownFolders, List<TreeViewItem<int>> allItems)
    {
        if (knownFolders.TryGetValue(path, out var item))
        {
            return item;
        }

        // If the folder is not the root "Assets", create its parent first.
        string parentPath = Path.GetDirectoryName(path);
        TreeViewItem<int> parentItem = null;
        if (!string.IsNullOrEmpty(parentPath) && parentPath != "Assets")
        {
            parentItem = GetOrCreateFolderItems(parentPath, ref currentId, knownFolders, allItems);
        }

        // Create the item for the current path.
        var newFolderItem = new SceneTreeViewItem
        {
            id = currentId++,
            displayName = Path.GetFileName(path),
            AssetPath = path,
            IsScene = false,
            Icon = GetCachedIcon(path) // Cache folder icon.
        };

        // Link to parent if it exists.
        parentItem?.AddChild(newFolderItem);

        knownFolders[path] = newFolderItem;
        allItems.Add(newFolderItem);

        return newFolderItem;
    }

    /// <summary>
    /// Fetches an asset's icon. This is now called only once per item during BuildRoot.
    /// </summary>
    private Texture2D GetCachedIcon(string path)
    {
        var obj = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path);
        if (obj == null) return null;

        Texture2D icon = AssetPreview.GetMiniThumbnail(obj);
        // Fallback for folders or if thumbnail generation fails.
        if (icon == null)
        {
            icon = AssetDatabase.GetCachedIcon(path) as Texture2D;
        }
        return icon;
    }

    /// <summary>
    /// Customizes the drawing of each row using cached data.
    /// </summary>
    protected override void RowGUI(RowGUIArgs args)
    {
        // Initialize the style only once.
        if (_importantLabelStyle == null)
        {
            _importantLabelStyle = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleRight };
        }

        var item = (SceneTreeViewItem)args.item;

        // --- Draw Icon ---
        Rect iconRect = args.rowRect;
        iconRect.x += GetContentIndent(item);
        iconRect.width = 16;
        if (item.Icon != null)
        {
            GUI.DrawTexture(iconRect, item.Icon, ScaleMode.ScaleToFit);
        }

        // --- Draw Label ---
        Rect labelRect = args.rowRect;
        labelRect.x += GetContentIndent(item) + 18; // spacing after icon

        if (item.IsScene)
        {
            // --- Draw "Important" Toggle for Scenes ---
            float toggleWidth = 18f;
            float labelWidth = 56f;
            Rect toggleRect = new Rect(args.rowRect.xMax - toggleWidth - 8, args.rowRect.y + 2, toggleWidth, args.rowRect.height - 4);
            Rect tagLabelRect = new Rect(toggleRect.x - labelWidth - 4, args.rowRect.y + 2, labelWidth, args.rowRect.height - 4);

            Rect labelClippedRect = labelRect;
            labelClippedRect.xMax = tagLabelRect.x - 4;

            DefaultGUI.Label(labelClippedRect, args.label, args.selected, args.focused);
            EditorGUI.LabelField(tagLabelRect, "Important", _importantLabelStyle);

            EditorGUI.BeginChangeCheck();
            bool toggled = GUI.Toggle(toggleRect, item.IsImportant, GUIContent.none);
            if (EditorGUI.EndChangeCheck())
            {
                item.IsImportant = toggled;
                SetIsImportantForPath(item.AssetPath, toggled);
                Repaint();
            }
        }
        else
        {
            // Non-scene rows just draw the label normally.
            DefaultGUI.Label(labelRect, args.label, args.selected, args.focused);
        }
    }

    /// <summary>
    /// Handles double-click events to open scenes.
    /// </summary>
    protected override void DoubleClickedItem(int id)
    {
        var item = (SceneTreeViewItem)FindItem(id, rootItem);
        if (item != null && item.IsScene)
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(item.AssetPath, UnityEditor.SceneManagement.OpenSceneMode.Single);
        }
    }

    /// <summary>
    /// Shows a context menu for marking scenes as important.
    /// </summary>
    protected override void ContextClickedItem(int id)
    {
        var menu = new GenericMenu();
        menu.AddItem(new GUIContent("Mark Selected Important"), false, () => ApplyImportantToSelection(true));
        menu.AddItem(new GUIContent("Unmark Selected Important"), false, () => ApplyImportantToSelection(false));
        menu.ShowAsContext();
    }

    private void ApplyImportantToSelection(bool value)
    {
        var selection = GetSelection();
        bool anyChanged = false;
        foreach (var id in selection)
        {
            var item = (SceneTreeViewItem)FindItem(id, rootItem);
            if (item != null && item.IsScene && item.IsImportant != value)
            {
                item.IsImportant = value;
                SetIsImportantForPath(item.AssetPath, value);
                anyChanged = true;
            }
        }

        if (anyChanged)
        {
            Repaint();
        }
    }

    #region Persistence
    private string ImportantKey(string assetPath) => "SceneTreeView_IsImportant:" + assetPath;
    private bool GetIsImportantForPath(string assetPath) => EditorPrefs.GetBool(ImportantKey(assetPath), false);
    private void SetIsImportantForPath(string assetPath, bool value) => EditorPrefs.SetBool(ImportantKey(assetPath), value);
    #endregion
}

/// <summary>
/// AssetPostprocessor to automatically refresh the SceneTreeView when assets change.
/// </summary>
public class SceneTreeViewAssetPostprocessor : AssetPostprocessor
{
    private static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets, string[] movedAssets, string[] movedFromAssetPaths, bool didDomainReload)
    {
        bool needsReload = false;

        // Check if any changed asset is a scene or a folder.
        foreach (string path in importedAssets.Concat(deletedAssets).Concat(movedAssets))
        {
            if (path.EndsWith(".unity") || AssetDatabase.IsValidFolder(path))
            {
                needsReload = true;
                break;
            }
        }

        if (needsReload)
        {
            // Invoke the static action to tell any active SceneTreeView window to reload.
            SceneTreeView.OnRequestReload?.Invoke();
        }
    }
}