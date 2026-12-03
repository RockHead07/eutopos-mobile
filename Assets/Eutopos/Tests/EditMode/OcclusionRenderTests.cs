using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace Eutopos.Core.Tests
{
    /// <summary>
    /// Uji render oklusi otomatis tanpa HP menggunakan kamera perspektif dan RenderTexture 256x256.
    /// Memverifikasi shader Eutopos/OccluderDepth, Eutopos/RouteArrow (bias kedalaman 0,20 m), dan Eutopos/XRayTint.
    /// </summary>
    public class OcclusionRenderTests
    {
        const int Width = 256;
        const int Height = 256;
        const int TestLayer = 31;

        static readonly Color ArrowBlue = new Color(0.18f, 0.44f, 0.87f, 0.9f);
        static readonly Color PinOrange = new Color(0.878f, 0.478f, 0.18f, 1f);
        static readonly Color PinXRayOrange = new Color(0.878f, 0.478f, 0.18f, 0.45f);

        readonly List<Object> created = new List<Object>();
        Camera cam;
        RenderTexture rt;
        Texture2D readback;

        [SetUp]
        public void SetUp()
        {
            rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32)
            {
                antiAliasing = 1,
            };
            rt.Create();
            readback = new Texture2D(Width, Height, TextureFormat.RGBA32, mipChain: false);

            var camGo = Track(new GameObject("OcclusionTestCamera"));
            camGo.layer = TestLayer;
            camGo.transform.position = new Vector3(0f, 1.4f, 0f);
            // Menghadap +Z dengan sedikit tunduk 15 derajat supaya lantai di z = 2 dan pin di y = 1,25 sama-sama masuk frustum 60 derajat.
            camGo.transform.rotation = Quaternion.Euler(15f, 0f, 0f);

            cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 60f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 50f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.cullingMask = 1 << TestLayer;
            cam.allowMSAA = false;
            cam.allowHDR = false;
            cam.targetTexture = rt;
        }

        [TearDown]
        public void TearDown()
        {
            if (cam != null) cam.targetTexture = null;
            for (int i = created.Count - 1; i >= 0; i--)
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            created.Clear();
            if (readback != null) Object.DestroyImmediate(readback);
            if (rt != null)
            {
                rt.Release();
                Object.DestroyImmediate(rt);
            }
        }

        T Track<T>(T obj) where T : Object
        {
            created.Add(obj);
            return obj;
        }

        static Shader RequireShader(string name)
        {
            var shader = Shader.Find(name);
            Assert.That(shader, Is.Not.Null, $"Shader '{name}' tidak ditemukan di batchmode.");
            return shader;
        }

        Color[] RenderPixels()
        {
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            readback.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, recalculateMipMaps: false);
            readback.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            RenderTexture.active = prev;
            return readback.GetPixels();
        }

        GameObject CreateBox(string name, Vector3 center, Vector3 size, Material mat)
        {
            var go = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            go.name = name;
            go.layer = TestLayer;
            var col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
            go.transform.position = center;
            go.transform.localScale = size;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        GameObject CreateFlatQuad(string name, float xMin, float xMax, float zMin, float zMax, float y, Material mat)
        {
            var mesh = Track(new Mesh { name = name + "Mesh" });
            mesh.vertices = new[]
            {
                new Vector3(xMin, y, zMin),
                new Vector3(xMin, y, zMax),
                new Vector3(xMax, y, zMax),
                new Vector3(xMax, y, zMin),
            };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.colors32 = new[]
            {
                new Color32(255, 255, 255, 255),
                new Color32(255, 255, 255, 255),
                new Color32(255, 255, 255, 255),
                new Color32(255, 255, 255, 255),
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            var go = Track(new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)));
            go.layer = TestLayer;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        GameObject CreateNoisyFloor(float xMin, float xMax, float zMin, float zMax, int nx, int nz, float ampM, int seed, Material mat)
        {
            // Tiap petak lantai diberi tinggi acak berbiji tetap dalam [-ampM, +ampM] di sekitar y = 0 (rata-rata 0),
            // meniru petak kedalaman HP yang berisik +-5 cm di atas dan di bawah lantai nyata.
            var rng = new System.Random(seed);
            int tileCount = nx * nz;
            var verts = new Vector3[tileCount * 4];
            var tris = new int[tileCount * 6];
            int v = 0, t = 0;
            for (int iz = 0; iz < nz; iz++)
            {
                float z0 = Mathf.Lerp(zMin, zMax, (float)iz / nz);
                float z1 = Mathf.Lerp(zMin, zMax, (float)(iz + 1) / nz);
                for (int ix = 0; ix < nx; ix++)
                {
                    float x0 = Mathf.Lerp(xMin, xMax, (float)ix / nx);
                    float x1 = Mathf.Lerp(xMin, xMax, (float)(ix + 1) / nx);
                    float sign = rng.Next(2) == 0 ? 1f : -1f;
                    float y = sign * (0.7f * ampM + (float)rng.NextDouble() * 0.3f * ampM);
                    verts[v] = new Vector3(x0, y, z0);
                    verts[v + 1] = new Vector3(x0, y, z1);
                    verts[v + 2] = new Vector3(x1, y, z1);
                    verts[v + 3] = new Vector3(x1, y, z0);
                    tris[t++] = v; tris[t++] = v + 1; tris[t++] = v + 2;
                    tris[t++] = v; tris[t++] = v + 2; tris[t++] = v + 3;
                    v += 4;
                }
            }

            var mesh = Track(new Mesh
            {
                name = "NoisyFloorMesh",
                indexFormat = IndexFormat.UInt32,
                vertices = verts,
                triangles = tris,
            });
            mesh.RecalculateBounds();

            var go = Track(new GameObject("NoisyFloor", typeof(MeshFilter), typeof(MeshRenderer)));
            go.layer = TestLayer;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        static bool IsArrowBlue(Color c) => c.b > 0.45f && c.b > c.r + 0.25f;

        static bool IsFullOrange(Color c) => c.r > 0.72f && c.r > c.g + 0.20f && c.g > c.b + 0.10f;

        static bool IsXRayOrange(Color c) => c.r > 0.20f && c.r < 0.70f && c.r > c.g + 0.08f && c.g > c.b + 0.05f;

        static int[] CollectMask(Color[] pixels, System.Func<Color, bool> predicate)
        {
            var indices = new List<int>();
            for (int i = 0; i < pixels.Length; i++)
                if (predicate(pixels[i])) indices.Add(i);
            return indices.ToArray();
        }

        static float PercentMatching(Color[] pixels, int[] mask, System.Func<Color, bool> predicate)
        {
            int hits = 0;
            for (int i = 0; i < mask.Length; i++)
                if (predicate(pixels[mask[i]])) hits++;
            return 100f * hits / mask.Length;
        }

        [Test]
        public void ArrowBehindOccluderIsHidden()
        {
            var arrowMat = Track(new Material(RequireShader("Eutopos/RouteArrow")));
            arrowMat.SetColor("_Color", ArrowBlue);
            var occMat = Track(new Material(RequireShader("Eutopos/OccluderDepth")));

            CreateFlatQuad("Arrow", -0.22f, 0.22f, 4.25f, 4.75f, 0.03f, arrowMat);
            var mask = CollectMask(RenderPixels(), IsArrowBlue);
            Assert.That(mask.Length, Is.GreaterThanOrEqualTo(20), "Wilayah panah di layar terlalu kecil.");

            CreateBox("Occluder", new Vector3(0f, 1.25f, 3f), new Vector3(0.6f, 2.5f, 0.6f), occMat);
            var pixels = RenderPixels();
            float bluePct = PercentMatching(pixels, mask, IsArrowBlue);
            TestContext.Out.WriteLine($"ArrowBehindOccluderIsHidden: blue={bluePct:0.00}% (mask={mask.Length} px, ambang < 2%)");
            Assert.That(bluePct, Is.LessThan(2f));
        }

        [Test]
        public void ArrowInFrontOfOccluderIsVisible()
        {
            var arrowMat = Track(new Material(RequireShader("Eutopos/RouteArrow")));
            arrowMat.SetColor("_Color", ArrowBlue);
            var occMat = Track(new Material(RequireShader("Eutopos/OccluderDepth")));

            CreateFlatQuad("Arrow", -0.25f, 0.25f, 1.75f, 2.25f, 0.03f, arrowMat);
            var mask = CollectMask(RenderPixels(), IsArrowBlue);
            Assert.That(mask.Length, Is.GreaterThanOrEqualTo(20), "Wilayah panah di layar terlalu kecil.");

            CreateBox("Occluder", new Vector3(0f, 1.25f, 3f), new Vector3(0.6f, 2.5f, 0.6f), occMat);
            var pixels = RenderPixels();
            float bluePct = PercentMatching(pixels, mask, IsArrowBlue);
            TestContext.Out.WriteLine($"ArrowInFrontOfOccluderIsVisible: blue={bluePct:0.00}% (mask={mask.Length} px, ambang > 60%)");
            Assert.That(bluePct, Is.GreaterThan(60f));
        }

        [Test]
        public void NoisyFloorDoesNotHideArrows()
        {
            var arrowMat = Track(new Material(RequireShader("Eutopos/RouteArrow")));
            arrowMat.SetColor("_Color", ArrowBlue);
            var floorMat = Track(new Material(RequireShader("Eutopos/OccluderDepth")));

            CreateFlatQuad("ArrowStrip", -0.275f, 0.275f, 2f, 6f, 0.03f, arrowMat);
            var mask = CollectMask(RenderPixels(), IsArrowBlue);
            Assert.That(mask.Length, Is.GreaterThanOrEqualTo(100), "Wilayah panah lantai terlalu kecil.");

            CreateNoisyFloor(-1.5f, 1.5f, 1.0f, 7.0f, 12, 24, 0.05f, 12345, floorMat);
            var pixels = RenderPixels();
            float bluePct = PercentMatching(pixels, mask, IsArrowBlue);
            TestContext.Out.WriteLine($"NoisyFloorDoesNotHideArrows: blue={bluePct:0.00}% (mask={mask.Length} px, ambang > 60%)");
            Assert.That(bluePct, Is.GreaterThan(60f));
        }

        [Test]
        public void PersonBoxHidesArrow()
        {
            var arrowMat = Track(new Material(RequireShader("Eutopos/RouteArrow")));
            arrowMat.SetColor("_Color", ArrowBlue);
            var personMat = Track(new Material(RequireShader("Eutopos/OccluderDepth")));

            CreateFlatQuad("Arrow", -0.22f, 0.22f, 2.75f, 3.25f, 0.03f, arrowMat);
            var mask = CollectMask(RenderPixels(), IsArrowBlue);
            Assert.That(mask.Length, Is.GreaterThanOrEqualTo(20), "Wilayah panah di layar terlalu kecil.");

            CreateBox("PersonBox", new Vector3(0f, 0.85f, 2f), new Vector3(0.5f, 1.7f, 0.3f), personMat);
            var pixels = RenderPixels();
            float bluePct = PercentMatching(pixels, mask, IsArrowBlue);
            TestContext.Out.WriteLine($"PersonBoxHidesArrow: blue={bluePct:0.00}% (mask={mask.Length} px, ambang < 2%)");
            Assert.That(bluePct, Is.LessThan(2f));
        }

        [Test]
        public void PinBehindOccluderShowsXRay()
        {
            var pinMat = Track(new Material(RequireShader("Sprites/Default")) { color = PinOrange });
            var xrayMat = Track(new Material(RequireShader("Eutopos/XRayTint")) { color = PinXRayOrange });
            var occMat = Track(new Material(RequireShader("Eutopos/OccluderDepth")));

            var pin = Track(GameObject.CreatePrimitive(PrimitiveType.Sphere));
            pin.name = "PinMarker";
            pin.layer = TestLayer;
            Object.DestroyImmediate(pin.GetComponent<Collider>());
            pin.transform.position = new Vector3(0f, 1.25f, 4.5f);
            pin.transform.localScale = Vector3.one * 0.25f;
            var pinMr = pin.GetComponent<MeshRenderer>();
            pinMr.sharedMaterial = pinMat;
            pinMr.shadowCastingMode = ShadowCastingMode.Off;
            pinMr.receiveShadows = false;

            var mask = CollectMask(RenderPixels(), IsFullOrange);
            Assert.That(mask.Length, Is.GreaterThanOrEqualTo(20), "Wilayah pin di layar terlalu kecil.");

            // Salinan x-ray berbagi mesh dan transform lokal identitas dengan penanda, sama seperti PoiPin.
            var xray = Track(new GameObject("XRay", typeof(MeshFilter), typeof(MeshRenderer)));
            xray.layer = TestLayer;
            xray.transform.SetParent(pin.transform, false);
            xray.GetComponent<MeshFilter>().sharedMesh = pin.GetComponent<MeshFilter>().sharedMesh;
            var xrayMr = xray.GetComponent<MeshRenderer>();
            xrayMr.sharedMaterial = xrayMat;
            xrayMr.shadowCastingMode = ShadowCastingMode.Off;
            xrayMr.receiveShadows = false;

            CreateBox("Occluder", new Vector3(0f, 1.25f, 3f), new Vector3(0.6f, 2.5f, 0.6f), occMat);
            var pixels = RenderPixels();
            float xrayPct = PercentMatching(pixels, mask, IsXRayOrange);
            float fullPct = PercentMatching(pixels, mask, IsFullOrange);
            TestContext.Out.WriteLine($"PinBehindOccluderShowsXRay: xray={xrayPct:0.00}%, full={fullPct:0.00}% (mask={mask.Length} px, ambang xray > 60% dan full == 0%)");
            Assert.That(xrayPct, Is.GreaterThan(60f));
            Assert.That(fullPct, Is.EqualTo(0f));
        }
    }
}
