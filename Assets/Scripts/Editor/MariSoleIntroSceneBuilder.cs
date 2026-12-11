#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.UI;
using Object = UnityEngine.Object;

/// <summary>Reproduces the approved brown/gold 3D concept in an independent scene.</summary>
public static class MariSoleIntroSceneBuilder
{
    public const string ScenePath = "Assets/Scenes/MariSole Intro.unity";
    private const string Folder = "Assets/Scenes/MariSoleIntro";
    private static Material walnut, dark, gold, cream, leather, soleMaterial, wood;
    private static TMP_FontAsset font;
    private static int meshIndex;
    private static readonly Color Cream = new Color32(241, 223, 183, 255);
    private static readonly Color Gold = new Color32(207, 159, 68, 255);

    [InitializeOnLoadMethod]
    private static void RegisterIntroPlayMode()
    {
        EditorApplication.playModeStateChanged -= PrepareIntroPlayback;
        EditorApplication.playModeStateChanged += PrepareIntroPlayback;
    }

    private static void PrepareIntroPlayback(PlayModeStateChange state)
    {
        string scene = SceneManager.GetActiveScene().name;
        if (scene != MariSoleIntroController.IntroScene && scene != MariSoleIntroController.MenuScene) return;
        if (state == PlayModeStateChange.ExitingEditMode)
            EditorApplication.isPaused = false;
        if (state != PlayModeStateChange.EnteredPlayMode) return;
        EditorApplication.isPaused = false;
        EditorApplication.delayCall += () =>
        {
            if (!EditorApplication.isPlaying) return;
            Type gameView = typeof(Editor).Assembly.GetType("UnityEditor.GameView");
            if (gameView != null) EditorWindow.GetWindow(gameView, false, "Game").Focus();
        };
    }

    [MenuItem("MariSole/Intro/Build 3D Introduction")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play mode first.");
        Scene previous = SceneManager.GetActiveScene();
        if (SceneManager.GetSceneByPath(ScenePath).isLoaded)
            throw new InvalidOperationException("Close MariSole Intro before rebuilding it.");
        EnsureFolder(Folder);
        EnsureFolder(Folder + "/Meshes");
        meshIndex = 0;
        CreateMaterials();
        font = IntroFont();
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        try
        {
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.22f, .16f, .105f);
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color32(27, 16, 9, 255);
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = .045f;
            GameObject environment = Child(null, "MariSole Intro — Workbench");
            BuildWorkbench(environment.transform);
            Light light = BuildLighting(environment.transform);
            Transform shoe = Child(null, "Assembling Leather Shoe").transform;
            shoe.position = new Vector3(0f, .09f, 0f);
            shoe.rotation = Quaternion.Euler(0, -.23f * Mathf.Rad2Deg, 0);
            Transform sole = Child(shoe, "01 — Sole").transform;
            Transform upper = Child(shoe, "02 — Leather Upper").transform;
            Transform details = Child(shoe, "03 — Laces and Hand Stitching").transform;
            GameObject[] stitches = BuildShoe(sole, upper, details);
            BuildDust(environment.transform);

            GameObject rig = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Samples/XR Interaction Toolkit/3.3.2/Starter Assets/Prefabs/XR Origin (XR Rig).prefab"), scene);
            rig.name = "Intro XR Player";
            // The same three-quarter composition as the sample, with a stationary physical VR viewpoint.
            Vector3 eye = new(4.5f, 3.7f, 6.4f);
            Quaternion view = Quaternion.LookRotation(new Vector3(0f, .6f, 0f) - eye);
            Camera vrCamera = rig.GetComponentInChildren<Camera>(true);
            rig.transform.position = eye - Vector3.up * 1.36144f;
            rig.transform.rotation = Quaternion.Euler(0f, view.eulerAngles.y, 0f);
            foreach (Behaviour behaviour in rig.GetComponentsInChildren<Behaviour>(true))
                if (behaviour.GetType().Namespace?.Contains(".Locomotion") == true) behaviour.enabled = false;
            var character = rig.GetComponent<CharacterController>();
            if (character != null) character.enabled = false;
            ConfigureCamera(vrCamera);
            GameObject cameraObject = Child(null, "Desktop Preview Camera");
            cameraObject.tag = "MainCamera";
            cameraObject.transform.SetPositionAndRotation(eye, view);
            Camera desktop = cameraObject.AddComponent<Camera>();
            ConfigureCamera(desktop);
            cameraObject.AddComponent<AudioListener>();
            cameraObject.SetActive(false);
            Child(null, "Intro XR Interaction Manager").AddComponent<XRInteractionManager>();
            GameObject events = Child(null, "Intro EventSystem");
            events.AddComponent<EventSystem>();
            events.AddComponent<XRUIInputModule>().enableXRInput = true;

            Canvas canvas = WorldCanvas("Introduction Typography", eye, view, vrCamera, 4.2f);
            Transform titleRoot = Child(canvas.transform, "MariSole Title Reveal", typeof(RectTransform)).transform;
            CanvasGroup title = titleRoot.gameObject.AddComponent<CanvasGroup>();
            Label(titleRoot, "TRADISYON · LIKHA · KARANASAN", 14, new Vector2(0, 345), new Vector2(850, 30), new Color32(217, 191, 141, 255));
            TMP_Text subtitle = Label(titleRoot, "SHOE MAKING SIMULATION", 14, new Vector2(0, 133), new Vector2(800, 30), Cream);
            subtitle.characterSpacing = 5f;
            ApplyLoadingLogo(titleRoot);
            TMP_Text caption = Label(canvas.transform, "Nagsisimula sa isang pundasyon.", 24,
                new Vector2(0, -267), new Vector2(1100, 60), Cream);
            caption.fontStyle = FontStyles.Italic;
            Transform entryRoot = Child(canvas.transform, "Continue — Existing Start Scene", typeof(RectTransform)).transform;
            CanvasGroup entry = entryRoot.gameObject.AddComponent<CanvasGroup>();
            RectTransform buttonRect = Rect(entryRoot, "Pumasok sa Menu", new Vector2(0, -247), new Vector2(365, 65));
            Image buttonImage = buttonRect.gameObject.AddComponent<Image>();
            buttonImage.color = Gold;
            Button button = buttonRect.gameObject.AddComponent<Button>();
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.1f, 1.1f, 1.1f);
            colors.pressedColor = new Color(.8f, .8f, .8f);
            button.colors = colors;
            TMP_Text continueLabel = Label(buttonRect, "PUMASOK SA MENU  →", 17, Vector2.zero, new Vector2(350, 60), new Color32(61, 41, 17, 255));
            TMP_Text continueHint = Label(entryRoot, "I-click para magpatuloy", 14, new Vector2(0, -305), new Vector2(800, 30), new Color32(212, 189, 150, 255));

            GameObject controllerObject = Child(null, "MariSole Intro Controller");
            MariSoleIntroController controller = controllerObject.AddComponent<MariSoleIntroController>();
            Canvas fadeCanvas = WorldCanvas("Intro Transition Fade", eye, view, vrCamera, .18f);
            fadeCanvas.sortingOrder = 32000;
            fadeCanvas.transform.localScale = Vector3.one;
            ((RectTransform)fadeCanvas.transform).sizeDelta = new Vector2(10, 10);
            Object.DestroyImmediate(fadeCanvas.GetComponent<TrackedDeviceGraphicRaycaster>());
            Object.DestroyImmediate(fadeCanvas.GetComponent<GraphicRaycaster>());
            RectTransform fadeRect = Rect(fadeCanvas.transform, "Brown Fade", Vector2.zero, new Vector2(10, 10));
            Image fadeImage = fadeRect.gameObject.AddComponent<Image>();
            fadeImage.color = new Color32(27, 16, 9, 255);
            fadeImage.raycastTarget = false;
            CanvasGroup fade = fadeCanvas.gameObject.AddComponent<CanvasGroup>();
            fade.blocksRaycasts = false;
            fade.interactable = false;
            SerializedObject data = new(controller);
            Assign(data, "shoe", shoe); Assign(data, "sole", sole); Assign(data, "leather", upper);
            Assign(data, "details", details); Assign(data, "workLight", light); Assign(data, "title", title);
            Assign(data, "entry", entry); Assign(data, "continueButton", button); Assign(data, "caption", caption);
            Assign(data, "continueLabel", continueLabel); Assign(data, "continueHint", continueHint);
            Assign(data, "fade", fade); Assign(data, "viewCamera", vrCamera); Assign(data, "desktopCamera", desktop);
            Assign(data, "xrPlayer", rig);
            SerializedProperty stitchArray = data.FindProperty("stitches"); stitchArray.arraySize = stitches.Length;
            for (int i = 0; i < stitches.Length; i++) stitchArray.GetArrayElementAtIndex(i).objectReferenceValue = stitches[i];
            data.ApplyModifiedPropertiesWithoutUndo();
            controller.ShowTime(0f);
            fade.alpha = 1f;
            EditorSceneManager.SaveScene(scene, ScenePath);
            // Append only: existing numeric scene references retain their original meaning.
            var buildScenes = EditorBuildSettings.scenes.ToList();
            int index = buildScenes.FindIndex(s => s.path == ScenePath);
            if (index < 0) buildScenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            else buildScenes[index] = new EditorBuildSettingsScene(ScenePath, true);
            EditorBuildSettings.scenes = buildScenes.ToArray();
            AssetDatabase.SaveAssets();
            Debug.Log("[MariSole Intro] Built separate 3D intro. Existing Start Scene and all original build indices are unchanged.");
        }
        finally
        {
            if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            EditorSceneManager.CloseScene(scene, true);
        }
    }

    public static void ApplyLoadingLogo(Transform titleRoot)
    {
        Texture2D emblem = Resources.Load<Texture2D>("MariSoleLoading/Emblem");
        Texture2D wordmark = Resources.Load<Texture2D>("MariSoleLoading/Wordmark");
        if (emblem == null || wordmark == null)
            throw new InvalidOperationException("MariSole loading screen logo assets are missing.");

        SetLogoImage(titleRoot, "MariSole Emblem", emblem, 262f, 445f);
        SetLogoImage(titleRoot, "MariSole Wordmark", wordmark, 180f, 325f);
        ((RectTransform)titleRoot.Find("TRADISYON · LIKHA · KARANASAN")).anchoredPosition = new Vector2(0, 345);
        ((RectTransform)titleRoot.Find("SHOE MAKING SIMULATION")).anchoredPosition = new Vector2(0, 133);
    }

    private static void SetLogoImage(Transform parent, string name, Texture2D texture, float y, float width)
    {
        var position = new Vector2(0, y);
        var size = new Vector2(width, width * texture.height / texture.width);
        var rect = parent.Find(name) as RectTransform ?? Rect(parent, name, position, size);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        var image = rect.GetComponent<RawImage>() ?? rect.gameObject.AddComponent<RawImage>();
        image.texture = texture;
        image.raycastTarget = false;
    }

    private static void ConfigureCamera(Camera camera)
    {
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color32(27, 16, 9, 255);
        camera.fieldOfView = 36;
        camera.nearClipPlane = .05f;
        camera.farClipPlane = 60;
        camera.allowHDR = true;
        var urp = camera.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() ??
                  camera.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        urp.renderPostProcessing = true;
    }

    private static void CreateMaterials()
    {
        walnut = Material("Walnut", "#59351E"); dark = Material("Dark Brown", "#25180F");
        gold = Material("Antique Gold", "#CF9F44", .55f, .35f); cream = Material("Cream Thread", "#EDD19B");
        leather = Material("Brown Leather", "#8C4824", 0, .52f); leather.SetFloat("_Cull", 0f);
        soleMaterial = Material("Dark Sole", "#352317"); wood = Material("Wood Grain", "#FFFFFF", 0, .18f);
        string texturePath = Folder + "/WoodGrain.asset";
        Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
        if (texture == null) { texture = new Texture2D(512, 128, TextureFormat.RGB24, true); AssetDatabase.CreateAsset(texture, texturePath); }
        else if (texture.mipmapCount <= 1)
        {
            var filtered = new Texture2D(512, 128, TextureFormat.RGB24, true);
            EditorUtility.CopySerialized(filtered, texture);
            Object.DestroyImmediate(filtered);
        }
        var random = new System.Random(31);
        for (int y = 0; y < 128; y++) for (int x = 0; x < 512; x++)
        {
            float grain = Mathf.Sin(y * .55f + Mathf.Sin(x * .014f) * 1.2f) * .025f + (float)random.NextDouble() * .015f;
            texture.SetPixel(x, y, new Color(.443f + grain, .278f + grain * .7f, .137f + grain * .4f));
        }
        texture.wrapMode = TextureWrapMode.Repeat; texture.filterMode = FilterMode.Trilinear;
        texture.anisoLevel = 8; texture.Apply(true); EditorUtility.SetDirty(texture);
        wood.mainTexture = texture; wood.mainTextureScale = new Vector2(2, 1);
    }

    private static Material Material(string name, string hex, float metallic = 0f, float smoothness = .3f)
    {
        string path = Folder + "/" + name + ".mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        ColorUtility.TryParseHtmlString(hex, out Color color); m.color = color;
        m.SetFloat("_Metallic", metallic); m.SetFloat("_Smoothness", smoothness); EditorUtility.SetDirty(m); return m;
    }

    private static void BuildWorkbench(Transform root)
    {
        for (int i = 0; i < 6; i++) Box(root, "Walnut Plank", new Vector3(7, .17f, .61f), new Vector3(0, -.13f, -1.53f + i * .62f), wood);
        Box(root, "Workbench Front Edge", new Vector3(7.2f, .32f, .17f), new Vector3(0, -.25f, 2), walnut);
        for (int side = -1; side <= 1; side += 2) Box(root, "Workbench Leg", new Vector3(.18f, 2.4f, .18f), new Vector3(side * 2.8f, -1.3f, 1.3f), walnut);
        Box(root, "Workshop Wall", new Vector3(12, 7, .25f), new Vector3(0, 2, -3.8f), dark);
        for (int i = 0; i < 7; i++) Box(root, "Wall Batten", new Vector3(.025f, 6, .04f), new Vector3(-4 + i * 1.3f, 2, -3.63f), walnut);
        Transform hammer = Child(root, "Shoemaker's Hammer").transform; hammer.localPosition = new Vector3(-2.2f, .08f, .5f); hammer.localRotation = Quaternion.Euler(0, -28.65f, 0);
        Box(hammer, "Wooden Handle", new Vector3(.12f, .12f, 1.05f), new Vector3(0, .05f, 0), walnut);
        Box(hammer, "Steel Head", new Vector3(.58f, .22f, .2f), new Vector3(0, .12f, -.48f), Material("Tool Steel", "#8C8170", .65f, .65f));
        Transform spool = Child(root, "Cream Thread Spool").transform; spool.localPosition = new Vector3(2, .13f, -.65f);
        Cylinder(spool, "Thread", .18f, .34f, new Vector3(0, .12f, 0), cream);
        Cylinder(spool, "Spool Top", .23f, .045f, new Vector3(0, .31f, 0), walnut);
        Cylinder(spool, "Spool Base", .23f, .045f, new Vector3(0, -.06f, 0), walnut);
        for (int i = 0; i < 9; i++) Ring(spool, "Wound Thread", new Vector3(0, -.015f + i * .034f, 0), .181f, .009f, gold);
        Tube(root, "Loose Thread", new[] { new Vector3(1.65f,.025f,.7f),new Vector3(1.9f,.04f,.3f),new Vector3(2.1f,.03f,.1f),new Vector3(2.2f,.02f,.4f) }, .012f, cream);
        Transform lamp = Child(root, "Brass Work Lamp").transform; lamp.localPosition = new Vector3(-3.3f, 0, -1.4f);
        Cylinder(lamp, "Lamp Foot", .4f, .12f, new Vector3(0, .02f, 0), dark);
        Tube(lamp, "Bent Brass Stem", new[] {Vector3.zero,new Vector3(0,1.5f,0),new Vector3(.5f,2.05f,0),new Vector3(1,2.05f,0)}, .035f, gold);
        Material shade = Material("Lamp Shade", "#CF9F44", .35f, .45f); shade.SetFloat("_Cull", 0f);
        MeshObject(lamp, "Gold Lamp Shade", Cone(.42f, .4f), shade).transform.localPosition = new Vector3(1, 1.9f, 0);
        Material glow = Material("Warm Bulb", "#FFE6AF"); glow.EnableKeyword("_EMISSION"); glow.SetColor("_EmissionColor", new Color(2.5f,1.8f,.9f));
        Sphere(lamp, "Warm Bulb", new Vector3(.085f,.085f,.085f), new Vector3(1,1.78f,0), glow);
    }

    private static Light BuildLighting(Transform root)
    {
        Light key = Child(root, "Warm Workbench Spotlight").AddComponent<Light>();
        key.type = LightType.Spot; key.color = new Color32(255,224,161,255); key.intensity = 3.2f;
        key.range = 25; key.spotAngle = 73; key.innerSpotAngle = 30; key.shadows = LightShadows.Soft;
        key.transform.position = new Vector3(-3,6,4); key.transform.LookAt(new Vector3(0,.1f,0));
        Light fill = Child(root, "Gold Rim Light").AddComponent<Light>(); fill.type = LightType.Point;
        fill.color = new Color32(215,159,89,255); fill.intensity = 3; fill.range = 12; fill.transform.position = new Vector3(3,2,-2);
        Light directional = Child(root, "Directional Light").AddComponent<Light>(); directional.type = LightType.Directional;
        directional.color = new Color32(255,223,174,255); directional.intensity = .5f; directional.transform.rotation = Quaternion.Euler(50,-30,0);
        var volume = Child(root, "Intro Color Grade").AddComponent<UnityEngine.Rendering.Volume>(); volume.isGlobal = true;
        string path = Folder + "/Intro Color Grade.asset";
        VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        if (profile == null) { profile = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(profile,path); }
        var tone = profile.TryGet(out UnityEngine.Rendering.Universal.Tonemapping oldTone) ? oldTone : profile.Add<UnityEngine.Rendering.Universal.Tonemapping>();
        tone.mode.Override(UnityEngine.Rendering.Universal.TonemappingMode.ACES);
        var adjust = profile.TryGet(out UnityEngine.Rendering.Universal.ColorAdjustments oldAdjust) ? oldAdjust : profile.Add<UnityEngine.Rendering.Universal.ColorAdjustments>(); adjust.postExposure.Override(.5f);
        foreach (var component in profile.components) if (!AssetDatabase.Contains(component)) AssetDatabase.AddObjectToAsset(component,profile);
        volume.sharedProfile = profile; EditorUtility.SetDirty(profile); return key;
    }

    private static float Width(float x) => Mathf.Max(.045f, Mathf.Pow(Mathf.Max(0, Mathf.Sin(Mathf.PI * (x + 1.44f) / 3f)), .3f) *
        (.43f + .10f * Mathf.Exp(-Mathf.Pow(x - .75f, 2) / .4f) - .09f * Mathf.Exp(-Mathf.Pow(x + .25f, 2) / .12f)));
    private static float Height(float x) => .24f + .48f * Mathf.Exp(-Mathf.Pow(x + .6f, 2) / .9f) + .04f * Mathf.Exp(-Mathf.Pow(x - .7f, 2) / .4f);

    private static GameObject[] BuildShoe(Transform sole, Transform upper, Transform details)
    {
        MeshObject(sole, "Dark Shaped Sole", SoleMesh(.025f,.155f,1), soleMaterial);
        MeshObject(sole, "Gold Welt", SoleMesh(.17f,.20f,1.01f), Material("Gold Welt", "#CF9F44", .12f, .3f));
        Box(sole,"Heel",new Vector3(.75f,.09f,.66f),new Vector3(-1,.015f,0),soleMaterial);
        List<Vector3> vertices = new(); List<int> indices = new(); const int nx=66, na=32;
        for(int i=0;i<=nx;i++) { float x=-1.44f+i/(float)nx*3; for(int j=0;j<=na;j++) {float a=j/(float)na*Mathf.PI; vertices.Add(new Vector3(x,.2f+Height(x)*Mathf.Pow(Mathf.Max(0,Mathf.Sin(a)),.7f),Width(x)*Mathf.Cos(a)));} }
        for(int i=0;i<nx;i++) for(int j=0;j<na;j++) { float x=-1.44f+(i+.5f)/nx*3; if(x>-1.22f&&x<-.43f&&j>7&&j<24)continue; int a=i*(na+1)+j,b=a+na+1; indices.AddRange(new[]{a,b,a+1,b,b+1,a+1}); }
        MeshObject(upper,"Sculpted Leather Upper",MakeMesh(vertices,indices),leather);
        var capVertices = new List<Vector3> { new Vector3(1.56f, .2f, 0f) };
        var capIndices = new List<int>();
        for (int j = 0; j <= na; j++)
        {
            float a = j / (float)na * Mathf.PI;
            capVertices.Add(new Vector3(1.56f, .2f + Height(1.56f) * Mathf.Pow(Mathf.Max(0, Mathf.Sin(a)), .7f), Width(1.56f) * Mathf.Cos(a)));
            if (j > 0) capIndices.AddRange(new[] { 0, j, j + 1 });
        }
        MeshObject(upper, "Closed Leather Toe", MakeMesh(capVertices, capIndices), leather);
        Sphere(upper,"Dark Leather Interior",new Vector3(.42f,.045f,.29f),new Vector3(-.84f,.53f,0),dark);
        var rim=new List<Vector3>(); for(int i=0;i<=56;i++){float a=i/56f*Mathf.PI*2,x=-.83f+.41f*Mathf.Cos(a);rim.Add(new Vector3(x,.2f+Height(x)*Mathf.Pow(Mathf.Sqrt(1-Mathf.Pow(.55f*Mathf.Sin(a),2)),.7f)+.015f,Width(x)*.55f*Mathf.Sin(a)));}
        Tube(upper,"Leather Collar",rim.ToArray(),.028f,Material("Leather Edge","#4B2916",0,.5f));
        var toe=new List<Vector3>(); for(int i=0;i<=30;i++){float a=i/30f*Mathf.PI;toe.Add(new Vector3(.73f,.205f+Height(.73f)*Mathf.Pow(Mathf.Max(0,Mathf.Sin(a)),.7f),Width(.73f)*Mathf.Cos(a)*1.005f));} Tube(upper,"Toe Cap Seam",toe.ToArray(),.008f,dark);
        List<GameObject> stitches=new(); foreach(int side in new[]{-1,1}) for(int i=0;i<47;i++){float x=-1.33f+i*.059f;stitches.Add(Tube(details,"Hand Stitch "+stitches.Count,new[]{new Vector3(x,.237f,side*(Width(x)+.006f)),new Vector3(x+.027f,.24f,side*(Width(x+.027f)+.006f))},.0065f,cream));}
        for(int i=0;i<4;i++){float x=-.32f+i*.16f,y=.22f+Height(x);Tube(details,"Cream Shoelace",new[]{new Vector3(x-.05f,y,-.17f),new Vector3(x+.04f,y+.035f,0),new Vector3(x+.08f,y,.17f)},.018f,cream);foreach(int side in new[]{-1,1})Ring(details,"Brass Eyelet",new Vector3(x,y-.006f,side*.18f),.032f,.009f,gold);}
        return stitches.ToArray();
    }

    private static Mesh SoleMesh(float bottom, float top, float scale)
    {
        List<Vector3> v=new(); List<int> t=new(); const int n=96;
        // Smooth footprint, slightly fuller at the toe and pinched through the waist.
        for(int level=0;level<2;level++){v.Add(new Vector3(0,level==0?bottom:top,0));for(int i=0;i<n;i++){float a=i/(float)n*Mathf.PI*2;float x=Mathf.Cos(a)*1.51f+.04f;float z=Mathf.Sin(a)*(.46f+.09f*Mathf.Exp(-Mathf.Pow(x-.8f,2)/.5f)-.08f*Mathf.Exp(-Mathf.Pow(x+.3f,2)/.16f));v.Add(new Vector3(x*scale,level==0?bottom:top,z*scale));}}
        for(int i=0;i<n;i++){int a=1+i,b=1+(i+1)%n,c=a+n+1,d=b+n+1;t.AddRange(new[]{0,a,b,n+1,d,c,a,c,b,b,c,d});}return MakeMesh(v,t);
    }

    private static void BuildDust(Transform root)
    {
        var random=new System.Random(31);Material dust=Material("Gold Dust","#DFB86F");dust.EnableKeyword("_EMISSION");dust.SetColor("_EmissionColor",Gold*.4f);
        for(int i=0;i<35;i++)Sphere(root,"Gold Dust",Vector3.one*.007f,new Vector3((float)random.NextDouble()*7-3.5f,(float)random.NextDouble()*3.5f,(float)random.NextDouble()*4-2),dust);
    }

    private static Mesh Cone(float radius,float height)
    {
        List<Vector3> v=new(); List<int> t=new();for(int i=0;i<32;i++){float a=i/32f*Mathf.PI*2,b=(i+1)/32f*Mathf.PI*2;int n=v.Count;v.Add(new Vector3(0,height/2,0));v.Add(new Vector3(Mathf.Cos(a)*radius,-height/2,Mathf.Sin(a)*radius));v.Add(new Vector3(Mathf.Cos(b)*radius,-height/2,Mathf.Sin(b)*radius));t.AddRange(new[]{n,n+2,n+1});}return MakeMesh(v,t);
    }

    private static GameObject Tube(Transform parent,string name,Vector3[] path,float radius,Material material)
    {
        List<Vector3> v=new(); List<int> t=new(); const int sides=7;
        for(int i=0;i<path.Length;i++){Vector3 tangent=(path[Mathf.Min(path.Length-1,i+1)]-path[Mathf.Max(0,i-1)]).normalized;Vector3 normal=Vector3.Cross(tangent,Mathf.Abs(Vector3.Dot(tangent,Vector3.up))>.95f?Vector3.right:Vector3.up).normalized;Vector3 binormal=Vector3.Cross(tangent,normal).normalized;for(int j=0;j<sides;j++){float a=j/(float)sides*Mathf.PI*2;v.Add(path[i]+(normal*Mathf.Cos(a)+binormal*Mathf.Sin(a))*radius);}if(i>0)for(int j=0;j<sides;j++){int a=(i-1)*sides+j,b=(i-1)*sides+(j+1)%sides,c=i*sides+j,d=i*sides+(j+1)%sides;t.AddRange(new[]{a,b,c,b,d,c});}}return MeshObject(parent,name,MakeMesh(v,t),material);
    }

    private static void Ring(Transform parent,string name,Vector3 center,float radius,float thickness,Material material)
    {
        Vector3[] p=new Vector3[33];for(int i=0;i<p.Length;i++){float a=i/32f*Mathf.PI*2;p[i]=center+new Vector3(Mathf.Cos(a)*radius,0,Mathf.Sin(a)*radius);}Tube(parent,name,p,thickness,material);
    }

    private static Mesh MakeMesh(List<Vector3> vertices,List<int> triangles)
    {
        Mesh m=new(){name="Intro Mesh "+meshIndex};m.SetVertices(vertices);m.SetTriangles(triangles,0);m.RecalculateNormals();m.RecalculateBounds();return m;
    }

    private static GameObject MeshObject(Transform parent,string name,Mesh mesh,Material material)
    {
        string path=Folder+"/Meshes/"+(meshIndex++).ToString("D3")+".asset";Mesh existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);if(existing==null){AssetDatabase.CreateAsset(mesh,path);}else{EditorUtility.CopySerialized(mesh,existing);Object.DestroyImmediate(mesh);mesh=existing;}
        GameObject g=Child(parent,name,typeof(MeshFilter),typeof(MeshRenderer));g.GetComponent<MeshFilter>().sharedMesh=mesh;g.GetComponent<MeshRenderer>().sharedMaterial=material;return g;
    }

    private static GameObject Primitive(Transform parent,string name,PrimitiveType type,Vector3 scale,Vector3 position,Material material)
    {
        GameObject g=GameObject.CreatePrimitive(type);g.name=name;g.transform.SetParent(parent,false);g.transform.localPosition=position;g.transform.localScale=scale;Object.DestroyImmediate(g.GetComponent<Collider>());g.GetComponent<Renderer>().sharedMaterial=material;return g;
    }
    private static void Box(Transform p,string n,Vector3 scale,Vector3 pos,Material m)=>Primitive(p,n,PrimitiveType.Cube,scale,pos,m);
    private static void Sphere(Transform p,string n,Vector3 radius,Vector3 pos,Material m)=>Primitive(p,n,PrimitiveType.Sphere,radius*2,pos,m);
    private static void Cylinder(Transform p,string n,float radius,float height,Vector3 pos,Material m)=>Primitive(p,n,PrimitiveType.Cylinder,new Vector3(radius*2,height/2,radius*2),pos,m);

    private static Canvas WorldCanvas(string name,Vector3 eye,Quaternion view,Camera camera,float distance)
    {
        GameObject g=Child(null,name,typeof(RectTransform),typeof(Canvas));Canvas c=g.GetComponent<Canvas>();c.renderMode=RenderMode.WorldSpace;c.worldCamera=camera;
        RectTransform rt=(RectTransform)g.transform;rt.sizeDelta=new Vector2(1400,1000);rt.localScale=Vector3.one*.003f;rt.SetPositionAndRotation(eye+view*Vector3.forward*distance,view);
        g.AddComponent<GraphicRaycaster>();g.AddComponent<TrackedDeviceGraphicRaycaster>();return c;
    }
    private static RectTransform Rect(Transform parent,string name,Vector2 pos,Vector2 size)
    {
        RectTransform r=(RectTransform)Child(parent,name,typeof(RectTransform)).transform;r.anchorMin=r.anchorMax=r.pivot=new Vector2(.5f,.5f);r.anchoredPosition=pos;r.sizeDelta=size;return r;
    }
    private static TMP_Text Label(Transform parent,string value,float size,Vector2 pos,Vector2 dimensions,Color color)
    {
        RectTransform r=Rect(parent,value,pos,dimensions);TextMeshProUGUI text=r.gameObject.AddComponent<TextMeshProUGUI>();text.font=font;text.text=value;text.fontSize=size;text.color=color;text.alignment=TextAlignmentOptions.Center;text.raycastTarget=false;text.textWrappingMode=TextWrappingModes.NoWrap;return text;
    }
    private static GameObject Child(Transform parent,string name,params Type[] types){GameObject g=new(name,types);if(parent!=null)g.transform.SetParent(parent,false);return g;}
    private static void Assign(SerializedObject o,string name,Object value)=>o.FindProperty(name).objectReferenceValue=value;
    private static TMP_FontAsset IntroFont()
    {
        string path = Folder + "/Intro Typography.asset";
        TMP_FontAsset asset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
        if (asset != null) return asset;
        Font source = AssetDatabase.LoadAssetAtPath<Font>("Assets/TextMesh Pro/Fonts/LiberationSans.ttf");
        asset = TMP_FontAsset.CreateFontAsset(source, 64, 7, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,
            1024, 1024, AtlasPopulationMode.Dynamic, false);
        asset.name = "MariSole Intro Typography";
        string characters = new string(Enumerable.Range(32, 95).Select(i => (char)i).ToArray()) + "·→";
        asset.TryAddCharacters(characters, out string missing);
        if (!string.IsNullOrEmpty(missing)) throw new InvalidOperationException("Intro font is missing: " + missing);
        asset.atlasPopulationMode = AtlasPopulationMode.Static;
        asset.fallbackFontAssetTable = new List<TMP_FontAsset>();
        AssetDatabase.CreateAsset(asset, path);
        AssetDatabase.AddObjectToAsset(asset.material, asset);
        foreach (Texture2D atlas in asset.atlasTextures) AssetDatabase.AddObjectToAsset(atlas, asset);
        EditorUtility.SetDirty(asset);
        return asset;
    }
    private static void EnsureFolder(string path){if(AssetDatabase.IsValidFolder(path))return;int slash=path.LastIndexOf('/');EnsureFolder(path.Substring(0,slash));AssetDatabase.CreateFolder(path.Substring(0,slash),path.Substring(slash+1));}
}
#endif
