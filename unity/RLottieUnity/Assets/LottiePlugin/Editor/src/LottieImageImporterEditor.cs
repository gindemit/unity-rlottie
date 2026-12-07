using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
#if UNITY_2020_2_OR_NEWER
using UnityEditor.AssetImporters;
#else
using UnityEditor.Experimental.AssetImporters;
#endif

namespace LottiePlugin.Editor
{
    [CustomEditor(typeof(LottieImageImporter))]
    internal sealed class LottieImageImporterEditor : ScriptedImporterEditor
    {
        private const string CopyMenu = "Assets/Lottie/Create Image-Ready Copy";

        private string _sourceFile;
        private DateTime _sourceModified;
        private long _sourceLength;
        private IReadOnlyList<LottieImageReference> _references = Array.Empty<LottieImageReference>();
        private string _sourceError;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            string path = ((LottieImageImporter)target).assetPath;
            DrawPath("Animation Source", path);
            RefreshReferences(path);

            if (_sourceError != null)
                EditorGUILayout.HelpBox(_sourceError, MessageType.Error);
            else if (_references.Count == 0)
                EditorGUILayout.LabelField("No external images in this animation.", EditorStyles.wordWrappedLabel);
            else
            {
                DrawImageReferences(path, serializedObject.FindProperty("_imageOverrides"));
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Use the imported TextAsset in your Lottie component.", EditorStyles.wordWrappedLabel);
            }

            serializedObject.ApplyModifiedProperties();
            ApplyRevertGUI();
        }

        private void RefreshReferences(string assetPath)
        {
            try
            {
                var file = new FileInfo(LottieImageImporter.GetSourceFile(assetPath));
                if (_sourceFile == file.FullName && _sourceModified == file.LastWriteTimeUtc && _sourceLength == file.Length)
                    return;

                _sourceFile = file.FullName;
                _sourceModified = file.LastWriteTimeUtc;
                _sourceLength = file.Length;
                _references = LottieImageAssets.GetExternalImages(File.ReadAllText(file.FullName));
                _sourceError = null;
            }
            catch (Exception exception) when (LottieImageImporter.IsImportError(exception))
            {
                _references = Array.Empty<LottieImageReference>();
                _sourceError = exception.Message;
            }
        }

        private void DrawImageReferences(string path, SerializedProperty overrides)
        {
            foreach (LottieImageReference image in _references)
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField(image.Id, EditorStyles.boldLabel);
                if (!string.IsNullOrEmpty(image.Directory))
                    DrawPath("JSON Folder", image.Directory);
                DrawPath("JSON Image", image.FileName);
                int index = FindOverride(overrides, image.Id);
                var previous = index < 0 ? null : OverrideImage(overrides, index).objectReferenceValue as Texture2D;
                var selected = (Texture2D)EditorGUILayout.ObjectField("Image Override", previous, typeof(Texture2D), false);
                if (selected != previous)
                    SetOverride(overrides, image.Id, index, selected);
                else if (index >= 0 && selected == null)
                {
                    EditorGUILayout.HelpBox("The assigned Image Override is missing.", MessageType.Error);
                    if (GUILayout.Button("Clear Missing Override"))
                        SetOverride(overrides, image.Id, index, null);
                    continue;
                }

                try
                {
                    string imagePath = LottieImageImporter.ResolveAssetPath(path, image, selected);
                    DrawPath("Project Image", imagePath);
                    if (!File.Exists(LottieImageImporter.GetSourceFile(imagePath)))
                        EditorGUILayout.HelpBox("Image file is missing. Add it at the project path or assign an override.", MessageType.Error);
                }
                catch (Exception exception) when (LottieImageImporter.IsImportError(exception))
                {
                    EditorGUILayout.HelpBox(exception.Message, MessageType.Error);
                }
            }
        }

        private static int FindOverride(SerializedProperty overrides, string id)
        {
            for (int i = 0; i < overrides.arraySize; i++)
                if (overrides.GetArrayElementAtIndex(i).FindPropertyRelative("Id").stringValue == id)
                    return i;
            return -1;
        }

        private static SerializedProperty OverrideImage(SerializedProperty overrides, int index)
        {
            return overrides.GetArrayElementAtIndex(index).FindPropertyRelative("Image");
        }

        private static void SetOverride(SerializedProperty overrides, string id, int index, Texture2D image)
        {
            if (image == null)
            {
                if (index >= 0)
                    overrides.DeleteArrayElementAtIndex(index);
                return;
            }

            if (index < 0)
            {
                index = overrides.arraySize;
                overrides.InsertArrayElementAtIndex(index);
                overrides.GetArrayElementAtIndex(index).FindPropertyRelative("Id").stringValue = id;
            }
            OverrideImage(overrides, index).objectReferenceValue = image;
        }

        private static void DrawPath(string label, string path)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(label);
                EditorGUILayout.SelectableLabel(path, EditorStyles.textField, GUILayout.Height(EditorGUIUtility.singleLineHeight));
            }
        }

        [MenuItem(CopyMenu, true)]
        private static bool CanCreateCopy()
        {
            string path = AssetDatabase.GetAssetPath(Selection.activeObject);
            return !string.IsNullOrEmpty(path) && path.StartsWith("Assets/", StringComparison.Ordinal) &&
                string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase);
        }

        [MenuItem(CopyMenu)]
        private static void CreateCopy()
        {
            string source = AssetDatabase.GetAssetPath(Selection.activeObject);
            string path = CreateImageReadyCopy(source);
            Selection.activeObject = AssetDatabase.LoadMainAssetAtPath(path) ?? AssetImporter.GetAtPath(path);
        }

        internal static string CreateImageReadyCopy(string source)
        {
            string path = AssetDatabase.GenerateUniqueAssetPath(Path.ChangeExtension(source, "lottiejson"));
            File.Copy(source, path);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return path;
        }
    }
}
