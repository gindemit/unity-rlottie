using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace LottiePlugin.Tests.Runtime
{
    public sealed class LottieMarkerSetTests
    {
        [Test]
        public void ParsesFractionalMarkersAndMapsNonZeroInPoint()
        {
            TextAsset fixture = Resources.Load<TextAsset>("marker_nonzero_ip");
            Assert.NotNull(fixture);
            LottieMarkerSet markers = LottieMarkerSet.Parse(fixture.text, 11);

            Assert.AreEqual(30, markers.FrameRate);
            Assert.AreEqual(10.5, markers.TimelineInPoint);
            Assert.AreEqual(3, markers.Markers.Count);
            LottieMarker idle = markers.Get("idle");
            Assert.AreEqual(0, idle.FirstRenderFrame);
            Assert.AreEqual(1, idle.LastRenderFrameInclusive);
            Assert.AreEqual(0, markers.Frame("idle", 0));
            Assert.AreEqual(1, markers.Frame("idle", 1));
            Assert.AreEqual(0, markers.Frame("idle", float.MinValue));
            Assert.AreEqual(1, markers.Frame("idle", float.MaxValue));
            Assert.AreEqual(2, markers.Get("escaped \" 花").FirstRenderFrame);
            Assert.AreEqual(10, markers.Get("point").FirstRenderFrame, "Point marker clamps to rlottie's final frame.");
            LottieMarker ignored;
            Assert.IsFalse(markers.TryGet("missing", out ignored));
            Assert.Throws<KeyNotFoundException>(() => markers.Get("missing"));
        }

        [Test]
        public void NormalizedFrameStartsAtRepresentableBoundary()
        {
            const string json = "{\"fr\":60,\"ip\":0,\"op\":10,\"markers\":[{\"cm\":\"clip\",\"tm\":2,\"dr\":6}]}";
            var markers = LottieMarkerSet.Parse(json, 10);
            Assert.AreEqual(6, markers.Frame("clip", 0.83333325f)); // Float immediately below 5f / 6f.
            Assert.AreEqual(7, markers.Frame("clip", 5f / 6f));
        }

        [TestCase(float.NaN)]
        [TestCase(float.NegativeInfinity)]
        [TestCase(float.PositiveInfinity)]
        public void MarkerFrameRejectsNonFinitePositions(float position)
        {
            var markers = LottieMarkerSet.Parse(Resources.Load<TextAsset>("marker_nonzero_ip").text, 11);
            var error = Assert.Throws<ArgumentException>(() => markers.Frame("idle", position));
            Assert.AreEqual("normalized", error.ParamName);
        }

        [Test]
        public void SameJsonInstanceSharesOneParse()
        {
            string json = Resources.Load<TextAsset>("marker_nonzero_ip").text;
            LottieMarkerSet first = LottieMarkerSet.Parse(json, 11);
            LottieMarkerSet second = LottieMarkerSet.Parse(json, 11);
            LottieMarkerSet copy = LottieMarkerSet.Parse(new string(json.ToCharArray()), 11);

            Assert.AreSame(first.Markers, second.Markers);
            Assert.AreNotSame(first.Markers, copy.Markers);
            CollectionAssert.AreEqual(copy.Markers, second.Markers);
            Assert.AreEqual(copy.Frame("idle", 1), second.Frame("idle", 1));
            Assert.AreEqual(10, LottieMarkerSet.Parse(json, 11).Get("point").FirstRenderFrame);
            Assert.AreEqual(4, LottieMarkerSet.Parse(json, 5).Get("point").FirstRenderFrame);
        }

        [TestCase("{\"ip\":0,\"op\":2,\"markers\":[]}")]
        [TestCase("{\"fr\":0,\"ip\":0,\"op\":2,\"markers\":[]}")]
        [TestCase("{\"fr\":30,\"ip\":0,\"op\":2,\"markers\":[{\"cm\":\"x\",\"tm\":0}]}")]
        [TestCase("{\"fr\":30,\"ip\":0,\"op\":2,\"markers\":[{\"cm\":\"x\",\"tm\":0,\"dr\":1},{\"cm\":\"x\",\"tm\":1,\"dr\":1}]}")]
        [TestCase("{\"fr\":30,\"ip\":0,\"op\":2,\"markers\":[{\"cm\":\"x\",\"tm\":0.1,\"dr\":0.1}]}")]
        public void RejectsMalformedMetadata(string json)
        {
            Assert.Throws<FormatException>(() => LottieMarkerSet.Parse(json, 3));
        }

        [TestCase(127, true)]
        [TestCase(128, false)]
        public void BoundsContainerDepthInSkippedArraysAndObjects(int nestedContainers, bool accepted)
        {
            string nested = "0";
            for (int i = 0; i < nestedContainers; i++)
                nested = i % 2 == 0 ? "[" + nested + "]" : "{\"value\":" + nested + "}";
            string json = "{\"fr\":30,\"ip\":0,\"op\":2,\"ignored\":" + nested + "}";
            if (accepted) Assert.AreEqual(0, LottieMarkerSet.Parse(json, 2).Markers.Count);
            else Assert.Throws<FormatException>(() => LottieMarkerSet.Parse(json, 2));
        }

        [TestCase("{\"shape\":{\"a\":1,\"a\":2}}")]
        [TestCase("{\"shape\":[{\"a\":1,\"\\u0061\":2}]}")]
        [TestCase("{\"shape\":{\"\\uD800\":1,\"\\ud800\":2}}")]
        [TestCase("{\"shape\":{\"x\":\"\\q\"}}")]
        [TestCase("{\"shape\":{\"x\":\"\\u12G4\"}}")]
        [TestCase("{\"shape\":{\"x\":1e+}}")]
        [TestCase("{\"shape\":{\"x\":01}}")]
        [TestCase("{\"shape\":[1,]}")]
        [TestCase("{\"shape\":{\"x\":1,}}")]
        public void IgnoredShapeSubtreesStillRejectMalformedJson(string ignored)
        {
            string json = "{\"fr\":60,\"ip\":0,\"op\":3,\"ignored\":" + ignored + "}";
            Assert.Throws<FormatException>(() => LottieMarkerSet.Parse(json, 3));
        }

        [Test]
        public void EscapedRootAndMarkerFieldsKeepTheirDecodedSemantics()
        {
            const string json = "{\"f\\u0072\":30,\"ip\":0,\"op\":3,\"m\\u0061rkers\":[{\"c\\u006d\":\"x\\n\\u82b1\",\"tm\":0,\"dr\":2}],\"unknown\":{\"Aa\":1,\"BB\":2}}";
            LottieMarkerSet markers = LottieMarkerSet.Parse(json, 3);
            Assert.AreEqual(30, markers.FrameRate);
            Assert.AreEqual(1, markers.Get("x\n花").LastRenderFrameInclusive);
            Assert.Throws<FormatException>(() => LottieMarkerSet.Parse("{\"fr\":30,\"f\\u0072\":30,\"ip\":0,\"op\":3}", 3));
        }

        [Test]
        public void PolynomialCollisionKeysAndSiblingScopesAreNotDuplicates()
        {
            const string json = "{\"fr\":60,\"ip\":0,\"op\":3,\"unknown\":[{\"Aa\":1,\"BB\":2},{\"Aa\":3,\"BB\":4}],\"markers\":[]}";
            Assert.AreEqual(0, LottieMarkerSet.Parse(json, 3).Markers.Count);
        }

        [TestCase("null")]
        [TestCase("false")]
        [TestCase("3")]
        [TestCase("\"not-an-array\"")]
        [TestCase("{}")]
        public void WrongTypedMarkersRetainTheExistingEmptyListBehavior(string value)
        {
            string json = "{\"fr\":60,\"ip\":0,\"op\":3,\"markers\":" + value + "}";
            Assert.AreEqual(0, LottieMarkerSet.Parse(json, 3).Markers.Count);
        }

        [TestCase("null")]
        [TestCase("[]")]
        [TestCase("{\"cm\":7,\"tm\":0,\"dr\":1}")]
        [TestCase("{\"cm\":\"x\",\"tm\":\"0\",\"dr\":1}")]
        [TestCase("{\"cm\":\"x\",\"tm\":0,\"dr\":false}")]
        public void SelectedMarkerTypesRemainStrict(string marker)
        {
            string json = "{\"fr\":60,\"ip\":0,\"op\":3,\"markers\":[" + marker + "]}";
            Assert.Throws<FormatException>(() => LottieMarkerSet.Parse(json, 3));
        }

        [Test]
        public void SharedParsedDocumentKeepsOwnerDisposalIndependent()
        {
            string json = Resources.Load<TextAsset>("marker_nonzero_ip").text;
            bool disposed = false;
            LottieMarkerSet first = LottieMarkerSet.Parse(json, 11, () => disposed);
            LottieMarkerSet second = LottieMarkerSet.Parse(json, 11, () => false);
            Assert.AreSame(first.Markers, second.Markers);
            disposed = true;
            Assert.Throws<ObjectDisposedException>(() => first.Get("idle"));
            Assert.AreEqual(0, second.Get("idle").FirstRenderFrame);
        }
    }
}
