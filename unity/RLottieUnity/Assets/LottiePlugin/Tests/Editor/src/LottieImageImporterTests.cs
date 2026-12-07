using System;
using System.IO;
using System.Text.RegularExpressions;
using LottiePlugin.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace LottiePlugin.Tests.Editor
{
    public sealed class LottieImageImporterTests
    {
        private const string RedPng =
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGP4z8DwHwAFAAH/iZk9HQAAAABJRU5ErkJggg==";
        private const string GreenPng =
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGNg+M/wHwAEAQH/cetH5QAAAABJRU5ErkJggg==";
        private string _folder;

        [SetUp]
        public void SetUp()
        {
            string name = "LottieImageImporterTests-" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", name);
            _folder = "Assets/" + name;
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(_folder);
        }

        [Test]
        public void ImageReadyCopyPreservesSourceAndRefreshesWhenSiblingImageChanges()
        {
            AssetDatabase.CreateFolder(_folder, "images");
            string imagePath = _folder + "/images/pipe.png";
            WriteImage(imagePath, RedPng);
            string source = _folder + "/animation.json";
            string json = Animation("images/", "pipe.png");
            File.WriteAllText(source, json);
            Import(source);
            string sourceGuid = AssetDatabase.AssetPathToGUID(source);

            string preparedPath = LottieImageImporterEditor.CreateImageReadyCopy(source);

            Assert.That(preparedPath, Is.EqualTo(_folder + "/animation.lottiejson"));
            Assert.That(File.ReadAllText(source), Is.EqualTo(json));
            Assert.That(File.ReadAllText(preparedPath), Is.EqualTo(json));
            Assert.That(AssetDatabase.AssetPathToGUID(source), Is.EqualTo(sourceGuid));
            AssertEmbeddedImage(preparedPath, RedPng);

            File.WriteAllBytes(imagePath, Convert.FromBase64String(GreenPng));
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            AssertEmbeddedImage(preparedPath, GreenPng);
        }

        [Test]
        public void ExplicitProjectImageReplacesAnAbsoluteExportPath()
        {
            string sibling = _folder + "/pipe.png";
            string replacement = _folder + "/replacement.png";
            WriteImage(sibling, RedPng);
            WriteImage(replacement, GreenPng);
            string source = _folder + "/animation.lottiejson";
            File.WriteAllText(source, Animation("", "pipe.png"));
            Import(source);

            var importer = (LottieImageImporter)AssetImporter.GetAtPath(source);
            var settings = new SerializedObject(importer);
            SerializedProperty overrides = settings.FindProperty("_imageOverrides");
            overrides.arraySize = 1;
            SerializedProperty entry = overrides.GetArrayElementAtIndex(0);
            entry.FindPropertyRelative("Id").stringValue = "image_0";
            entry.FindPropertyRelative("Image").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>(replacement);
            settings.ApplyModifiedPropertiesWithoutUndo();
            File.WriteAllText(source, Animation("D:/Projects/Test/Assets/Lottie/", "pipe.png"));
            importer.SaveAndReimport();

            AssertEmbeddedImage(source, GreenPng);
            Assert.That(AssetDatabase.LoadAssetAtPath<TextAsset>(source).text, Does.Not.Contain("D:/Projects/Test/"));
        }

        [Test]
        public void MissingImageReportsExpectedPathAndRecoversWhenAdded()
        {
            string source = _folder + "/animation.lottiejson";
            File.WriteAllText(source, Animation("", "missing.png"));
            LogAssert.Expect(LogType.Error, new Regex("Lottie image 'image_0'.*No image at 'Assets/.*?/missing\\.png'"));
            Import(source);

            Assert.That(AssetDatabase.LoadAssetAtPath<TextAsset>(source), Is.Null);
            File.WriteAllBytes(_folder + "/missing.png", Convert.FromBase64String(RedPng));
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            AssertEmbeddedImage(source, RedPng);
        }

        private static string Animation(string directory, string file)
        {
            return "{\"v\":\"5.7.3\",\"fr\":30,\"ip\":0,\"op\":15,\"w\":8,\"h\":8," +
                "\"assets\":[{\"id\":\"image_0\",\"w\":1,\"h\":1,\"u\":\"" + directory +
                "\",\"p\":\"" + file + "\",\"e\":0}],\"layers\":[]}";
        }

        private static void AssertEmbeddedImage(string path, string base64)
        {
            var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.text, Does.Contain("data:image/png;base64," + base64));
        }

        private static void WriteImage(string path, string base64)
        {
            File.WriteAllBytes(path, Convert.FromBase64String(base64));
            Import(path);
        }

        private static void Import(string path)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        }
    }
}
