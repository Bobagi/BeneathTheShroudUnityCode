using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// A house that moves (27/11, Gustavo: "os fungos nas portas estão completamente estáticos... tudo no jogo parece muito
// estático, então adicione animações às coisas, e melhore também a iluminação, ela está muito arcade").
//   Growths: every fungus, silk and nest material goes to Horror/Living Lit (Art/Shaders/Living): the mass breathes and
//   its pustules beat, each colony at its own moment. Cloth and plants (curtains, reeds, grass tufts, trees) sway with
//   a wandering wind. All of it in the vertex stage: no component per object, nothing per frame on the CPU.
//   Lamps: LampFlutter on the fittings' parent, one lamp near the player stuttering now and then.
//   Light, less of an arcade: the fungi were pure neon that lit nothing round them. Their glow is halved and its tint
//   pulled towards grey (the textures are Dayse's and stay as they are), each grown doorway throws a faint light of its
//   colour on the frame and the floor (GameTuning.growthSpill), the torch's cone in the fog almost goes
//   (GameTuning.torchFogBeam: the light on the wall shows the beam), and the grade gives up some contrast and saturation.
// `Horror > Flooded House > Vida: aplicar` does it on the open scene and its materials; the house builder calls it too.
public static partial class FloodedHouseBuilder
{
    private const string LivingShader = "Horror/Living Lit";

    // (material name prefix, breathing amplitude m, speed, spread, pustule amplitude m, cells per metre, drift, beat)
    private static readonly (string prefix, Vector4 breath, Vector4 pustule)[] LivingGrowths =
    {
        ("FungusYellow", new Vector4(0.005f, 0.9f, 2.2f, 0f), new Vector4(0.018f, 13f, 0.10f, 2.0f)),
        ("FungusBlue", new Vector4(0.005f, 1.0f, 2.0f, 0f), new Vector4(0.011f, 10f, 0.12f, 2.4f)),
        ("Fungus_Bracket", new Vector4(0.002f, 0.7f, 2.0f, 0f), new Vector4(0.004f, 9f, 0.08f, 1.6f)),
        ("Fungus_", new Vector4(0.004f, 1.0f, 2.4f, 0f), new Vector4(0.009f, 12f, 0.12f, 2.2f)),
        ("FungusSilk", new Vector4(0.008f, 0.7f, 1.4f, 0f), new Vector4(0.006f, 5f, 0.08f, 1.5f)),
        ("SilkWallPatch", new Vector4(0.008f, 0.7f, 1.4f, 0f), new Vector4(0.006f, 5f, 0.08f, 1.5f)),
        ("SilkNest", new Vector4(0.010f, 0.6f, 1.2f, 0f), new Vector4(0.006f, 5f, 0.08f, 1.5f)),
        ("MushroomGoblet", new Vector4(0.004f, 0.8f, 1.5f, 0f), new Vector4(0.006f, 8f, 0.10f, 1.8f)),
        ("RiftiaColony", new Vector4(0.004f, 1.2f, 3.0f, 0f), new Vector4(0.008f, 10f, 0.15f, 2.6f)),
        ("HeartPalm", new Vector4(0.005f, 1.3f, 1.0f, 0f), new Vector4(0.004f, 6f, 0.10f, 2.6f)),
        ("EggEmbryoInside", new Vector4(0.003f, 1.4f, 1.0f, 0f), new Vector4(0.004f, 14f, 0.10f, 2.8f)),
        ("EggMount", new Vector4(0.003f, 0.9f, 2.0f, 0f), new Vector4(0.005f, 10f, 0.10f, 2.0f)),
    };

    // (material name, sway amplitude m, speed, 1 = hangs from the top)
    private static readonly (string name, float amplitude, float speed, float fromTop)[] LivingSway =
    {
        ("VictorianCurtains", 0.030f, 0.9f, 1f),
        ("AquaticReeds", 0.045f, 1.3f, 0f),
        ("GardenTuft", 0.030f, 1.7f, 0f),
        ("FloodedTree", 0.050f, 0.6f, 0f),
        ("SwampTree", 0.050f, 0.6f, 0f),
        ("AbyssalTree", 0.040f, 0.5f, 0f),
        ("IslandTree", 0.080f, 0.6f, 0f),
    };

    [MenuItem("Horror/Flooded House/Vida: aplicar")]
    private static void LivingMenu()
    {
        Debug.Log("[FloodedHouse] " + ApplyLiving());
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
    }

    internal static string ApplyLiving()
    {
        Shader living = Shader.Find(LivingShader);
        if (living == null)
        {
            return "no shader " + LivingShader;
        }

        // The materials the scene draws with, by name; the mesh of one of its renderers gives a sway its height.
        Dictionary<Material, Renderer> used = new Dictionary<Material, Renderer>();
        foreach (MeshRenderer r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include))
        {
            Material m = r.sharedMaterial;
            if (m != null && !used.ContainsKey(m))
            {
                used.Add(m, r);
            }
        }

        int growths = 0, swaying = 0;
        foreach (KeyValuePair<Material, Renderer> pair in used)
        {
            Material m = pair.Key;
            if (m.shader.name != "Universal Render Pipeline/Lit" && m.shader != living)
            {
                continue;
            }

            int g = System.Array.FindIndex(LivingGrowths, x => m.name.StartsWith(x.prefix));
            int s = System.Array.FindIndex(LivingSway, x => m.name == x.name);
            if (g < 0 && s < 0)
            {
                continue;
            }

            int queue = m.renderQueue;
            m.shader = living;
            m.renderQueue = queue;
            if (g >= 0)
            {
                m.SetVector("_Breath", LivingGrowths[g].breath);
                m.SetVector("_Pustule", LivingGrowths[g].pustule);
                m.SetVector("_Sway", new Vector4(0f, 1f, 1f, 0f));
                growths++;
            }
            else
            {
                // The model's height along its own up axis (+Z, Blender's), in metres of the world.
                MeshFilter filter = pair.Value.GetComponent<MeshFilter>();
                Bounds b = filter != null && filter.sharedMesh != null ? filter.sharedMesh.bounds : new Bounds(Vector3.zero, Vector3.one);
                float height = Mathf.Max(0.1f, b.max.z * pair.Value.transform.lossyScale.x);
                if (b.min.z < -0.25f * b.size.z)
                {
                    Debug.LogWarning("[FloodedHouse] " + m.name + ": the mesh's up axis is not +Z from its base (bounds " + b + "), sway skipped.");
                    m.SetVector("_Sway", new Vector4(0f, 1f, 1f, 0f));
                }
                else
                {
                    m.SetVector("_Sway", new Vector4(LivingSway[s].amplitude, LivingSway[s].speed, height, LivingSway[s].fromTop));
                }

                m.SetVector("_Breath", Vector4.zero);
                m.SetVector("_Pustule", new Vector4(0f, 1f, 0f, 0f));
                swaying++;
            }

            EditorUtility.SetDirty(m);
        }

        GameTuning tuning = GameTuning.Instance;
        // ---------------- light: the neon down, a spill up, the drawn beam almost out, a calmer grade
        tuning.blueFungusGlow = Mathf.Min(tuning.blueFungusGlow, 0.2f);
        tuning.yellowFungusGlow = Mathf.Min(tuning.yellowFungusGlow, 0.14f);
        tuning.torchBeamAir = Mathf.Min(tuning.torchBeamAir, 0.035f);
        EditorUtility.SetDirty(tuning);
        foreach (TunedGrowths tuned in Object.FindObjectsByType<TunedGrowths>(FindObjectsInactive.Include))
        {
            SerializedObject so = new SerializedObject(tuned);
            so.FindProperty("blueTint").colorValue = new Color(0.42f, 0.66f, 0.82f);
            so.FindProperty("yellowTint").colorValue = new Color(0.8f, 0.8f, 0.42f);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        foreach (Material m in used.Keys)
        {
            if (m.name.StartsWith("FungusBlue"))
            {
                m.SetColor("_EmissionColor", new Color(0.42f, 0.66f, 0.82f) * tuning.blueFungusGlow);
                EditorUtility.SetDirty(m);
            }
            else if (m.name.StartsWith("FungusYellow"))
            {
                m.SetColor("_EmissionColor", new Color(0.8f, 0.8f, 0.42f) * tuning.yellowFungusGlow);
                EditorUtility.SetDirty(m);
            }
        }

        int spills = 0;
        foreach (GrowthBarrier barrier in Object.FindObjectsByType<GrowthBarrier>(FindObjectsInactive.Include))
        {
            Transform growth = barrier.transform.Find("Growth");
            if (growth == null)
            {
                continue;
            }

            Transform old = growth.Find("Spill");
            if (old != null)
            {
                Object.DestroyImmediate(old.gameObject);
            }

            string kind = growth.GetComponentsInChildren<Renderer>(true).Select(r => r.sharedMaterial != null ? r.sharedMaterial.name : "").FirstOrDefault(n => n.StartsWith("FungusBlue") || n.StartsWith("FungusYellow"));
            if (kind == null || tuning.growthSpill <= 0f)
            {
                continue;
            }

            bool blue = kind.StartsWith("FungusBlue");
            GameObject spill = new GameObject("Spill");
            spill.transform.SetParent(growth, false);
            spill.transform.localPosition = new Vector3(0f, 1.15f, 0f);
            Light light = spill.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = blue ? new Color(0.45f, 0.7f, 0.9f) : new Color(0.85f, 0.8f, 0.4f);
            light.intensity = (blue ? 1.6f : 0.9f) * tuning.growthSpill;
            light.range = 3.2f;
            light.shadows = LightShadows.None;
            UniversalAdditionalLightData data = spill.AddComponent<UniversalAdditionalLightData>();
            data.renderingLayers = uint.MaxValue;
            light.renderingLayerMask = -1;
            spills++;
        }

        string grade = "";
        foreach (Volume volume in Object.FindObjectsByType<Volume>(FindObjectsInactive.Include))
        {
            if (volume.name != "HouseVolume" || volume.sharedProfile == null)
            {
                continue;
            }

            if (volume.sharedProfile.TryGet(out ColorAdjustments adjust))
            {
                adjust.contrast.Override(HouseContrast);
                adjust.saturation.Override(HouseSaturation);
                EditorUtility.SetDirty(volume.sharedProfile);
                grade = " grade " + HouseContrast + "/" + HouseSaturation;
            }
        }

        // ---------------- the old wiring
        GameObject lamps = GameObject.Find("ManorLamps");
        if (lamps != null && lamps.GetComponent<LampFlutter>() == null)
        {
            lamps.AddComponent<LampFlutter>();
        }

        Shader.SetGlobalFloat("_LivingMotion", tuning.livingMotion);
        Shader.SetGlobalFloat("_LivingWind", tuning.windSway);
        return "living: " + growths + " growth materials, " + swaying + " swaying, " + spills + " spill lights," + grade + ", flutter " + (lamps != null);
    }

    // The house's grade (27/11): was contrast 24, saturation -14 under ACES; reds and blues came out as poster colours.
    internal const float HouseContrast = 15f;
    internal const float HouseSaturation = -24f;
}
