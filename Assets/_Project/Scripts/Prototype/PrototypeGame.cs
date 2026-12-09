using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace SnowGame.Prototype
{
    public sealed class PrototypeGame : MonoBehaviour
    {
        public const float FinishZ = 620;
        public const float FreestyleFinishZ = 2688;
        public static readonly float[] FreestyleJumpZ = {
            155, 240, 440, 525, 765, 850,
            1140, 1225, 1465, 1550, 1790, 1875, 2115, 2200, 2440, 2525
        };
        public Material SurfaceTemplate;
        public bool EnableSkills;
        public bool EnableFreestyle;
        public TimeRideCourse TimeRide;
        public MotorSettings Movement = new MotorSettings();
        public TrickSettings Tricks = new TrickSettings();
        public CourseProgress Course { get; private set; }
        public TrickController Skills { get; private set; }
        public float FinalTime { get { return RaceTime + penalty + (Course == null ? 0 : Course.Penalty); } }
        public SnowboardMotor Rider { get; private set; }
        public PrototypeInput Controls { get; private set; }
        public bool Finished { get; private set; }
        public float RaceTime { get; private set; }
        public int Respawns { get; private set; }
        public bool Paused { get; private set; }
        FollowCamera follow;
        Text hud, banner, skillHud;
        RectTransform safeRoot;
        GameObject pausePanel;
        RectTransform pauseMenu, trickMenu;
        readonly PrototypeTouchControl[] trickControls = new PrototypeTouchControl[4];
        readonly UnityEngine.UI.Button[] slotButtons = new UnityEngine.UI.Button[4];
        readonly UnityEngine.UI.Button[] libraryButtons = new UnityEngine.UI.Button[AirTrickLibrary.Entries.Count];
        Text controlHelp, trickInstructions;
        int selectedSlot = -1;
        static readonly Vector2[] TrickPositions = {
            new Vector2(-293, 115), new Vector2(-264, 224), new Vector2(-175, 295), new Vector2(-63, 304)
        };
        float countdown = 3;
        float respawnAt = -1;
        float checkpoint = 8;
        float penalty;
        Vector3 previousPosition;
        bool checkpointSwitch;
        bool checkpointRightFootForward = true;
        Renderer[][] gateRenderers;
        SnowContactEffects snowContact;
        Material green, red;
        Material snow, blue, orange, dark, wood;
        Mesh courseMesh, valleyMesh;
        Material mountainRock, mountainSnow;
        Font font;
        Texture2D joystickTexture;
        Sprite joystickSprite, buttonFace, glossSprite;
        Texture2D buttonTexture, glossTexture;
        Image chargeRing;
        static readonly float[] Humps = { 220f, 420f };
        static readonly float[] Checkpoints = { 150f, 300f, 450f };
        static readonly float[] FreestyleCheckpoints = { 105f, 350f, 675f, 980f, 1285f, 1610f, 1935f, 2260f, 2585f };
        float CourseEnd { get { return TimeRide ? TimeRide.Finish : EnableFreestyle ? FreestyleFinishZ : FinishZ; } }

        public static float Height(float z)
        {
            float result = 22 - z * .16f + Mathf.Sin(z * .025f) * 1.2f;
            // Continuous rounded terrain humps: no collider seams or gaps.
            foreach (float center in Humps)
            {
                float t = Mathf.Clamp01((z - center + 12) / 24);
                if (z >= center - 12 && z <= center + 12) result += Mathf.Sin(t * Mathf.PI) * 2.5f;
            }
            return result;
        }
        public float HeightAt(float z) { return HeightAt(0, z); }
        public float HeightAt(float x, float z)
        {
            if (!EnableFreestyle) return Height(z);
            float result = 22 - z * .36f + Mathf.Sin(z * .012f) * 1.5f;
            float lane = Mathf.Clamp01((15f - Mathf.Abs(x)) / 5f);
            lane = lane * lane * (3 - 2 * lane);
            foreach (float center in FreestyleJumpZ)
            {
                float t = (z - (center - 36)) / 68f;
                if (t <= 0 || t >= 1) continue;
                float rise = Mathf.Clamp01(t / .55f);
                float fall = Mathf.Clamp01((1 - t) / .45f);
                float profile = t < .55f ? rise * rise * (3 - 2 * rise) : fall * fall * (3 - 2 * fall);
                result += 3.3f * profile * lane;
            }
            return result;
        }
        public int JumpIndexAt(float x, float z)
        {
            if (TimeRide) return TimeRide.JumpIndex(Rider.transform.position);
            if (!EnableFreestyle || Mathf.Abs(x) > 15) return 0;
            for (int i = 0; i < FreestyleJumpZ.Length; i++)
                if (Mathf.Abs(z - FreestyleJumpZ[i]) < 36) return i + 1;
            return 0;
        }
        Vector3 Spawn(float z) { return TimeRide ? TimeRide.ResetTo(z) : new Vector3(0, HeightAt(z) + .85f, z); }

        void Awake()
        {
            Application.targetFrameRate = 60;
            Screen.orientation = ScreenOrientation.LandscapeLeft;
            Time.timeScale = 1;
            snow = Mat("Snow", new Color(.85f, .93f, 1));
            blue = Mat("Blue", new Color(.04f, .32f, .65f));
            orange = Mat("Orange", new Color(1, .28f, .07f));
            dark = Mat("Dark", new Color(.04f, .1f, .14f));
            wood = Mat("Wood", new Color(.25f, .14f, .08f));
            if (EnableSkills)
            {
                green = Mat("Gate passed", new Color(.1f, .8f, .3f));
                if (!EnableFreestyle)
                {
                    Course = new CourseProgress();
                    red = Mat("Gate missed", new Color(.9f, .12f, .1f));
                }
            }
            if (TimeRide) TimeRide.Initialize();
            else BuildCourse();
            BuildLighting();
            Controls = gameObject.AddComponent<PrototypeInput>();
            Controls.Freestyle = EnableFreestyle;
            var player = new GameObject(EnableSkills ? "Rider - M1" : "Rider - M0");
            player.transform.SetParent(transform);
            player.transform.position = Spawn(8);
            Rider = player.AddComponent<SnowboardMotor>();
            Rider.Input = Controls; Rider.Game = this;
            Rider.Settings = Movement;
            Rider.Freestyle = EnableFreestyle;
            if (EnableSkills)
            {
                Skills = player.AddComponent<TrickController>(); Skills.Game = this; Skills.Settings = Tricks;
                Skills.Freestyle = EnableFreestyle;
                Rider.Skills = Skills;
                Controls.Skills = Skills;
            }
            var visual = new GameObject("Rider visual").transform;
            visual.SetParent(player.transform, false);
            Rider.Visual = visual;
            var authoredRider = EnableFreestyle ? Resources.Load<GameObject>("FreestyleRider") : null;
            if (!authoredRider) authoredRider = Resources.Load<GameObject>("MeshyRider") ?? Resources.Load<GameObject>("Rider01");
            FreestyleRiderRig freestyleRig = null;
            if (authoredRider)
            {
                // Keep the board just above the snow and roll the rider around the board,
                // rather than the capsule center high above it.
                visual.localPosition = new Vector3(0, -.63f, 0);
                var model = Instantiate(authoredRider, visual, false);
                freestyleRig = model.GetComponent<FreestyleRiderRig>();
                model.transform.localPosition = Vector3.zero;
                var animation = model.AddComponent<RiderAnimationBridge>();
                animation.Motor = Rider; animation.Input = Controls; animation.Skills = Skills;
            }
            else
            {
            Shape("Board", PrimitiveType.Cube, visual, new Vector3(0, -.65f, 0), new Vector3(.48f, .1f, 1.65f), blue, false);
            Shape("Jacket", PrimitiveType.Capsule, visual, new Vector3(0, .05f, 0), new Vector3(.6f, .46f, .45f), orange, false);
            Shape("Helmet", PrimitiveType.Sphere, visual, new Vector3(0, .75f, 0), Vector3.one * .43f, dark, false);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                Shape("Leg", PrimitiveType.Cube, visual, new Vector3(sign * .16f, -.4f, 0), new Vector3(.16f, .4f, .22f), dark, false);
                var arm = Shape("Arm", PrimitiveType.Cube, visual, new Vector3(sign * .4f, .2f, 0), new Vector3(.45f, .15f, .18f), orange, false);
                if (Skills && sign == -1) Skills.GrabArm = arm.transform;
            }
            }
            if (EnableFreestyle)
            {
                var effects = new GameObject("Snow contact effects");
                effects.transform.SetParent(transform, false);
                snowContact = effects.AddComponent<SnowContactEffects>();
                snowContact.Initialize(Rider, freestyleRig, snow);
            }
            var cameraObject = new GameObject("Prototype Camera", typeof(Camera), typeof(AudioListener));
            cameraObject.transform.SetParent(transform);
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = TimeRide ? new Color(.31f, .49f, .65f) : new Color(.55f, .75f, .88f);
            camera.farClipPlane = TimeRide ? 4200f : EnableFreestyle ? 650 : 220;
            follow = cameraObject.AddComponent<FollowCamera>(); follow.Target = Rider; follow.Snap();
            BuildUI();
            Restart();
        }

        Material Mat(string label, Color color)
        {
            // Serialized material reference preserves the shader and its variants in player builds.
            var mat = new Material(SurfaceTemplate) { name = label, color = color };
            mat.SetFloat("_Smoothness", .18f);
            return mat;
        }
        GameObject Shape(string label, PrimitiveType kind, Transform parent, Vector3 position, Vector3 scale, Material mat, bool collision)
        {
            var go = GameObject.CreatePrimitive(kind); go.name = label;
            go.transform.SetParent(parent, false); go.transform.localPosition = position; go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!collision) { go.GetComponent<Collider>().enabled = false; Destroy(go.GetComponent<Collider>()); }
            else go.layer = 9;
            return go;
        }

        void BuildMountainValley()
        {
            // The piste has its own continuous collider. These ridges extend beyond both ends.
            float[] widths = { 0f, 40f, 77f, 126f, 184f, 240f };
            float[] heights = { -2f, -1f, 13f, 52f, 106f, 54f };
            int columns = widths.Length * 2 - 1;
            int rows = Mathf.CeilToInt((CourseEnd + 900f) / 30f) + 1;
            var vertices = new Vector3[rows * columns];
            var rock = new System.Collections.Generic.List<int>();
            var caps = new System.Collections.Generic.List<int>();
            for (int row = 0; row < rows; row++)
            {
                float z = row * 30f - 150f;
                float valleyFloor = HeightAt(40f, Mathf.Min(z, CourseEnd + 25f))
                    + Mathf.Max(0f, z - CourseEnd - 25f) * .32f;
                for (int col = 0; col < columns; col++)
                {
                    int side = col - columns / 2;
                    int band = Mathf.Abs(side);
                    float noise = Mathf.PerlinNoise(z * .008f + 42f, side < 0 ? 1.7f : 15.3f);
                    float relief = .44f + 1.22f * noise + .16f * Mathf.Sin(z * .049f + side);
                    float x = Mathf.Sign(side) * (widths[band] + (band > 1 ? 20f * (noise - .5f) : 0f));
                    int index = row * columns + col;
                    vertices[index] = new Vector3(x, valleyFloor + (band < 2 ? heights[band] : heights[band] * relief), z);
                    if (row == 0 || col == 0) continue;
                    int a = index - columns - 1;
                    AddFace(a, index - 1, a + 1);
                    AddFace(a + 1, index - 1, index);
                }
            }
            valleyMesh = new Mesh { name = "Alpine valley", vertices = vertices, subMeshCount = 2 };
            valleyMesh.SetTriangles(rock, 0);
            valleyMesh.SetTriangles(caps, 1);
            valleyMesh.RecalculateNormals();
            var valley = new GameObject("Mountain ridges", typeof(MeshFilter), typeof(MeshRenderer));
            valley.transform.SetParent(transform, false);
            valley.GetComponent<MeshFilter>().sharedMesh = valleyMesh;
            mountainRock = Mat("Blue granite", new Color(.28f, .40f, .51f));
            mountainSnow = Mat("Alpine snow", new Color(.60f, .74f, .83f));
            valley.GetComponent<MeshRenderer>().sharedMaterials = new[] { mountainRock, mountainSnow };

            void AddFace(int a, int b, int c)
            {
                Vector3 normal = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]).normalized;
                var surface = normal.y < .69f ? rock : caps;
                surface.Add(a); surface.Add(b); surface.Add(c);
            }
        }

        void BuildCourse()
        {
            if (EnableFreestyle) BuildMountainValley();
            int rows = Mathf.CeilToInt((CourseEnd + 40) / 2) + 1;
            int columns = EnableFreestyle ? 9 : 5;
            var vertices = new Vector3[rows * columns];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[(rows - 1) * (columns - 1) * 6];
            for (int r = 0; r < rows; r++)
            for (int c = 0; c < columns; c++)
            {
                float z = r * 2 - 20;
                float x = (c - columns / 2) * (EnableFreestyle ? 10 : 9);
                vertices[r * columns + c] = new Vector3(x, HeightAt(x, z), z);
                uv[r * columns + c] = new Vector2(c, z / 10);
            }
            int k = 0;
            for (int r = 0; r < rows - 1; r++)
            for (int c = 0; c < columns - 1; c++)
            {
                int a = r * columns + c;
                triangles[k++] = a; triangles[k++] = a + columns; triangles[k++] = a + 1;
                triangles[k++] = a + 1; triangles[k++] = a + columns; triangles[k++] = a + columns + 1;
            }
            var mesh = new Mesh { name = "Continuous M0 slope", vertices = vertices, uv = uv, triangles = triangles };
            courseMesh = mesh;
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var slope = new GameObject("Snow slope", typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider));
            slope.transform.SetParent(transform); slope.layer = 8;
            slope.GetComponent<MeshFilter>().sharedMesh = mesh;
            slope.GetComponent<MeshRenderer>().sharedMaterial = snow;
            slope.GetComponent<MeshCollider>().sharedMesh = mesh;
            for (int i = 0; i < (EnableFreestyle ? Mathf.CeilToInt(CourseEnd / 30f) : 45); i++)
            {
                float z = 25 + i * (EnableFreestyle ? 30 : 13);
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = side * ((EnableFreestyle ? 32 : 12) + (i % 3) * 1.4f);
                    Shape("Tree trunk", PrimitiveType.Cylinder, transform, new Vector3(x, HeightAt(x, z) + 1, z), new Vector3(.6f, 1, .6f), wood, true);
                    Shape("Snow canopy", PrimitiveType.Sphere, transform, new Vector3(x, HeightAt(x, z) + 3, z), new Vector3(3, 4, 3), blue, false);
                }
            }
            for (int i = 0; i < (EnableFreestyle ? Mathf.CeilToInt((CourseEnd - 70f) / 84f) : 8); i++)
            {
                float z = 70 + i * (EnableFreestyle ? 84 : 65);
                float x = EnableFreestyle ? (i % 2 == 0 ? -18f : 18f) : (i % 2 == 0 ? -4.5f : 4.5f);
                Shape("Avoid rock", PrimitiveType.Sphere, transform, new Vector3(x, HeightAt(x, z) + .6f, z), new Vector3(2, 1.8f, 2.5f), dark, true);
            }
            float[] markers;
            if (EnableFreestyle)
            {
                markers = new float[FreestyleCheckpoints.Length + 2];
                markers[0] = 8f;
                System.Array.Copy(FreestyleCheckpoints, 0, markers, 1, FreestyleCheckpoints.Length);
                markers[markers.Length - 1] = CourseEnd;
            }
            else markers = new[] { 8f, 150f, 300f, 450f, FinishZ };
            foreach (float z in markers)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = side * (EnableFreestyle ? 30 : 9);
                    Shape("Route marker", PrimitiveType.Cube, transform, new Vector3(x, HeightAt(x, z) + 2, z), new Vector3(.2f, 4, .2f), orange, false);
                }
                if (z == CourseEnd)
                    Shape("Finish arch", PrimitiveType.Cube, transform, new Vector3(0, HeightAt(z) + 4, z), new Vector3(EnableFreestyle ? 60 : 18, .5f, .3f), orange, false);
            }
            if (Course != null)
            {
                gateRenderers = new Renderer[Course.GateZ.Length][];
                for (int i = 0; i < Course.GateZ.Length; i++)
                {
                    float z = Course.GateZ[i], x = Course.GateX[i];
                    gateRenderers[i] = new Renderer[3];
                    for (int side = 0; side < 2; side++)
                        gateRenderers[i][side] = Shape("Gate " + (i + 1), PrimitiveType.Cube, transform,
                            new Vector3(x + (side == 0 ? -1 : 1) * CourseProgress.HalfWidth, HeightAt(z) + 2.5f, z),
                            new Vector3(.18f, 5, .18f), orange, false).GetComponent<Renderer>();
                    gateRenderers[i][2] = Shape("Gate lintel", PrimitiveType.Cube, transform,
                        new Vector3(x, HeightAt(z) + 5, z), new Vector3(CourseProgress.HalfWidth * 2, .2f, .18f), orange, false).GetComponent<Renderer>();
                }
            }
            if (EnableSkills)
                foreach (float z in EnableFreestyle ? FreestyleJumpZ : Humps)
                {
                    int jumpIndex = EnableFreestyle ? System.Array.IndexOf(FreestyleJumpZ, z) : -1;
                    float cue = z - (EnableFreestyle ? (jumpIndex % 2 == 0 ? 65 : 43) : 7);
                    SnowStripe("Jump cue", 0, cue, EnableFreestyle ? 22 : 12, blue);
                    if (EnableFreestyle)
                    {
                        float nearCue = z - 58;
                        if (cue != nearCue)
                            SnowStripe("Jump approach cue", 0, nearCue, 22, blue);
                        SnowStripe("Takeoff lip", 0, z, 20, orange, 1.2f, .08f);
                        SnowStripe("Landing cue", 0, z + 48, 22, green);
                        for (int side = -1; side <= 1; side += 2)
                        {
                            float bypassX = side * 25;
                            SnowStripe("Bypass approach", bypassX, cue, 4, green);
                            SnowStripe("Bypass exit", bypassX, z + 48, 4, green);
                        }
                        for (int side = -1; side <= 1; side += 2)
                            Shape("Jump side marker", PrimitiveType.Cube, transform,
                                new Vector3(side * 12, HeightAt(z - 22) + 1.5f, z - 22), new Vector3(.25f, 3, .25f), blue, false);
                    }
                }
        }

        void BuildLighting()
        {
            var lightObject = new GameObject("Sun", typeof(Light));
            lightObject.transform.SetParent(transform); lightObject.transform.rotation = Quaternion.Euler(45, -30, 0);
            var sun = lightObject.GetComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.2f;
            sun.shadows = LightShadows.Soft;
            if (TimeRide)
            {
                // Match the warm sun and blue skylight of the authored Blender scene.
                sun.transform.rotation = Quaternion.LookRotation(new Vector3(-.4394f, -.6428f, .6275f));
                sun.color = new Color(1f, .90f, .82f);
                sun.intensity = 1.18f;
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(.33f, .38f, .64f);
                RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Custom;
                RenderSettings.customReflection = TimeRide.valleyReflection;
                RenderSettings.fog = false;
                return;
            }
            RenderSettings.ambientLight = new Color(.65f, .72f, .8f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(.55f, .75f, .88f); RenderSettings.fogStartDistance = 80; RenderSettings.fogEndDistance = EnableFreestyle ? 520 : 210;
        }

        void SnowStripe(string label, float x, float z, float width, Material material, float depth = .7f, float lift = .04f)
        {
            var stripe = Shape(label, PrimitiveType.Cube, transform, new Vector3(x, HeightAt(x, z) + lift, z),
                new Vector3(width, .06f, depth), material, false);
            if (EnableFreestyle)
            {
                float rise = HeightAt(x, z + .5f) - HeightAt(x, z - .5f);
                stripe.transform.localRotation = Quaternion.LookRotation(new Vector3(0f, rise, 1f));
            }
        }

        void Update()
        {
            UpdateSafeArea();
            if (UnityEngine.Input.GetKeyDown(KeyCode.Escape))
            {
                if (Paused && trickMenu && trickMenu.gameObject.activeSelf) ShowTrickMenu(false);
                else TogglePause();
            }
            if (UnityEngine.Input.GetKeyDown(KeyCode.R) && !Paused) { if (Finished) Restart(); else RequestRespawn(true); }
            if (Paused) return;
            if (countdown > 0)
            {
                countdown -= Time.deltaTime; banner.text = "READY  " + Mathf.CeilToInt(countdown);
                if (countdown <= 0) { Rider.SetRunning(true); Controls.Enabled = true; banner.text = ""; }
            }
            else if (!Finished)
            {
                RaceTime += Time.deltaTime;
                if (respawnAt >= 0 && Time.time >= respawnAt) CompleteRespawn();
                float z = TimeRide ? TimeRide.Distance : Rider.transform.position.z;
                Vector3 current = Rider.transform.position;
                if (respawnAt < 0 && Course != null)
                {
                    int before = Course.Next;
                    Course.Advance(previousPosition, current);
                    for (int i = before; i < Course.Next; i++)
                        foreach (var marker in gateRenderers[i]) marker.sharedMaterial = Course.Results[i] == 1 ? green : red;
                }
                if (TimeRide && respawnAt < 0)
                {
                    float point = TimeRide.Checkpoint();
                    if (point > checkpoint && Rider.Grounded)
                    {
                        checkpoint = point;
                        checkpointSwitch = Skills.Switch;
                        checkpointRightFootForward = Skills.RightFootForward;
                    }
                    if (z >= CourseEnd) Finish();
                }
                else if (respawnAt < 0 && Rider.Grounded && Mathf.Abs(Rider.transform.position.x) < (EnableFreestyle ? 30 : 10))
                {
                    foreach (float point in EnableFreestyle ? FreestyleCheckpoints : Checkpoints)
                        if (z >= point && checkpoint < point)
                        {
                            checkpoint = point;
                            checkpointSwitch = Skills && Skills.Switch;
                            checkpointRightFootForward = !Skills || Skills.RightFootForward;
                        }
                    if (!EnableSkills && z >= CourseEnd) Finish();
                }
                if (!TimeRide && EnableSkills && respawnAt < 0 && previousPosition.z < CourseEnd && z >= CourseEnd
                    && Mathf.Abs(current.x) <= (EnableFreestyle ? 30 : 9) && current.y - HeightAt(current.x, z) <= 5 && current.y - HeightAt(current.x, z) >= -.2f) Finish();
                previousPosition = current;
            }
            if (chargeRing) chargeRing.fillAmount = Mathf.Clamp01(Rider.ChargeSeconds / 3f);
            float speed = EnableFreestyle ? Rider.TravelSpeed : Rider.Speed;
            float progress = Mathf.Clamp((TimeRide ? TimeRide.Distance : Rider.transform.position.z) - 8, 0, CourseEnd - 8);
            hud.text = string.Format("3dSnow / {6}\nTIME  {0:0.0}s   +{1:0}s\nSPEED  {2:0} km/h\n{7}  {3:0}/{4:0}m   RESET {5}",
                RaceTime, penalty + (Course == null ? 0 : Course.Penalty), speed * 3.6f, progress, CourseEnd - 8, Respawns,
                TimeRide ? "TIME RIDE" : EnableFreestyle ? "FREESTYLE" : EnableSkills ? "M1" : "M0", EnableFreestyle ? "COURSE" : "DISTANCE");
            if (EnableFreestyle) hud.text += string.Format("\nTARGET {0:0} km/h  CHARGE {1:0.0}s  {2}", Rider.SpeedCap * 3.6f, Rider.ChargeSeconds, Rider.CarveLevel);
            if (TimeRide) hud.text += "   CARTS " + TimeRide.Cartridges + (TimeRide.Boosting ? "   BOOST" : "");
            if (skillHud)
                skillHud.text = EnableFreestyle
                    ? string.Format("SCORE {0}   COMBO x{1}   BEST x{2}\nMETHOD {3}   180 {4}\n{5}", Skills.Score, Skills.Combo, Skills.BestCombo, Skills.SuccessfulGrabs, Skills.SuccessfulSpins, Skills.Feedback)
                    : string.Format("GATES {0}/{1}   MISSED {2}\nGRAB {3}   180 {4}   RAMPS {5}/2   {6}\n{7}",
                        Course.Passed, Course.GateZ.Length, Course.Missed, Skills.SuccessfulGrabs, Skills.SuccessfulSpins,
                        Skills.TutorialLandings, Skills.Switch ? "SWITCH" : "REGULAR", Skills.Feedback);
        }
        public void RequestRespawn(bool manual)
        {
            if (Finished || countdown > 0 || respawnAt >= 0 || Paused) return;
            if (manual) penalty += 3;
            if (!manual) Rider.GetComponentInChildren<RiderAnimationBridge>()?.PlayFall();
            if (Skills) { Skills.RestoreStance(checkpointSwitch, checkpointRightFootForward); Skills.BreakCombo(); }
            Respawns++; Controls.Enabled = false; ReleaseTouches(); Rider.SetRunning(false);
            respawnAt = Time.time + .7f; banner.text = "BACK TO CHECKPOINT";
        }
        void CompleteRespawn()
        {
            respawnAt = -1; Rider.SetRunning(true); Rider.ResetAt(Spawn(checkpoint));
            previousPosition = Spawn(checkpoint);
            Controls.Enabled = true; follow.Snap(); banner.text = "";
        }
        void Finish()
        {
            if (Finished) return;
            if (Skills) Skills.Cancel(Skills.Switch);
            Finished = true; Controls.Enabled = false; ReleaseTouches(); Rider.SetRunning(false);
            if (EnableFreestyle)
                banner.text = string.Format("FINISH\nSCORE {0}   BEST COMBO x{1}\nTIME {2:0.00}s\nRESTART to try again", Skills.Score, Skills.BestCombo, RaceTime);
            else if (Course == null)
                banner.text = string.Format("FINISH\n{0:0.00}s + {1:0}s = {2:0.00}s\nPress RESTART to try again", RaceTime, penalty, FinalTime);
            else
                banner.text = string.Format("FINISH  {0:0.00}s\nRun {1:0.00}s + Gates {2:0}s + Reset {3:0}s\nBADGES: ALL GATES {4} / RAMPS {5} / TRICKS {6}\nRESTART to improve your run", FinalTime, RaceTime, Course.Penalty, penalty,
                    Course.Passed == Course.GateZ.Length ? "YES" : "NO", Skills.TutorialLandings == 2 ? "YES" : "NO",
                    Skills.SuccessfulGrabs > 0 && Skills.SuccessfulSpins > 0 ? "YES" : "NO");
        }
        public void Restart()
        {
            Time.timeScale = 1; Paused = false; pausePanel.SetActive(false);
            Finished = false; RaceTime = 0; penalty = 0; Respawns = 0; checkpoint = 8; countdown = 3; respawnAt = -1;
            if (TimeRide) TimeRide.Restart();
            previousPosition = Spawn(8); checkpointSwitch = false; checkpointRightFootForward = true;
            if (Skills) Skills.ResetRun();
            if (Course != null) { Course.Reset(); foreach (var group in gateRenderers) foreach (var marker in group) marker.sharedMaterial = orange; }
            Controls.Enabled = false; ReleaseTouches(); Rider.SetRunning(false); Rider.ResetAt(Spawn(8)); follow.Snap();
            if (snowContact) snowContact.Clear();
        }
        public void TogglePause()
        {
            if (Finished) return;
            Paused = !Paused; Time.timeScale = Paused ? 0 : 1;
            if (Paused && Skills) Skills.ReleaseGrab();
            Controls.Enabled = !Paused && countdown <= 0 && respawnAt < 0;
            if (Paused && trickMenu) ShowTrickMenu(false);
            ReleaseTouches(); pausePanel.SetActive(Paused);
        }
        void ReleaseTouches()
        {
            Controls.Clear();
            foreach (var touch in GetComponentsInChildren<PrototypeTouchControl>(true)) touch.Release();
            foreach (var stick in GetComponentsInChildren<PrototypeJoystick>(true)) stick.Release();
        }
        void OnApplicationFocus(bool focus) { if (!focus && !Paused && !Finished && Rider) TogglePause(); }
        void OnApplicationPause(bool paused) { if (paused && !Paused && !Finished && Rider) TogglePause(); }
        void OnDestroy()
        {
            Time.timeScale = 1;
            foreach (var material in new[] { snow, blue, orange, dark, wood, green, red, mountainRock, mountainSnow }) if (material) Destroy(material);
            if (valleyMesh) Destroy(valleyMesh);
            if (courseMesh) Destroy(courseMesh);
            if (glossSprite) Destroy(glossSprite);
            if (glossTexture) Destroy(glossTexture);
            if (buttonFace) Destroy(buttonFace);
            if (buttonTexture) Destroy(buttonTexture);
            if (joystickSprite) Destroy(joystickSprite);
            if (joystickTexture) Destroy(joystickTexture);
        }

        void BuildUI()
        {
            font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            var canvas = new GameObject("Prototype HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.transform.SetParent(transform);
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720); scaler.matchWidthOrHeight = .5f;
            safeRoot = Rect("Safe area", canvas.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            if (!FindObjectOfType<EventSystem>()) new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule)).transform.SetParent(transform);
            var status = Panel("Status", safeRoot, Vector2.up, Vector2.up, new Vector2(220, -115), new Vector2(420, 160));
            hud = Label("HUD", status, "", Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-20, -12), 24);
            hud.alignment = TextAnchor.UpperLeft;
            banner = Label("Banner", safeRoot, "", new Vector2(.5f, .55f), new Vector2(.5f, .55f), Vector2.zero, new Vector2(940, 200), 28);
            controlHelp = Label("Help", safeRoot, EnableFreestyle
                ? "A/D TURN   W SPEED   SPACE JUMP   ESC PAUSE"
                : "A/D: TURN   S: BRAKE   SPACE: JUMP   E: TRICK   R: RESET   ESC: PAUSE", new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -20), new Vector2(1000, 32), 18);
            if (EnableSkills && !TimeRide)
            {
                var panel = Panel("Skills status", safeRoot, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(120, -115), new Vector2(590, 140));
                skillHud = Label("Skills", panel, "", Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-12, -10), 20);
                if (!EnableFreestyle)
                {
                    var trick = Panel("Trick", safeRoot, Vector2.right, Vector2.right, new Vector2(-180, 255), new Vector2(200, 80));
                    var touch = trick.gameObject.AddComponent<PrototypeTouchControl>(); touch.Input = Controls; touch.IsTrick = true;
                    Label("Trick label", trick, "TRICK / E", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 24);
                }
            }
            if (EnableFreestyle)
            {
                BuildJoystick();
                BuildActionButtons();
            }
            else
            {
                var steering = Panel("Steering", safeRoot, Vector2.zero, Vector2.zero, new Vector2(190, 105), new Vector2(320, 145));
                var touch = steering.gameObject.AddComponent<PrototypeTouchControl>(); touch.Input = Controls; touch.IsSteering = true;
                Label("Turn label", steering, "<   DRAG TO TURN   >", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 24);
                var brake = Panel("Brake", safeRoot, Vector2.right, Vector2.right, new Vector2(-270, 95), new Vector2(160, 120));
                brake.gameObject.AddComponent<PrototypeTouchControl>().Input = Controls;
                Label("Brake label", brake, "BRAKE", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 26);
                var jump = Panel("Jump", safeRoot, Vector2.right, Vector2.right, new Vector2(-90, 115), new Vector2(150, 150));
                var jumpTouch = jump.gameObject.AddComponent<PrototypeTouchControl>(); jumpTouch.Input = Controls; jumpTouch.IsJump = true;
                Label("Jump label", jump, "JUMP", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 26);
            }
            Button("PAUSE", safeRoot, Vector2.one, new Vector2(-90, -40), new Vector2(150, 55), TogglePause);
            Button("RESTART", safeRoot, Vector2.one, new Vector2(-90, -105), new Vector2(150, 55), Restart);
            pausePanel = Panel("Pause overlay", safeRoot, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject;
            pausePanel.GetComponent<Image>().color = new Color(.02f, .06f, .1f, .95f);
            pauseMenu = Rect("Pause menu", pausePanel.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Vector2 center = Vector2.one * .5f;
            Vector2 menuButtonSize = new Vector2(280, 60);
            bool configurable = EnableFreestyle && EnableSkills;
            float firstRow = configurable ? 68 : 0;
            Label("Pause title", pauseMenu, "PAUSED", center, center, Vector2.up * (firstRow + 84), new Vector2(500, 72), 40);
            Button("RESUME", pauseMenu, center, Vector2.up * firstRow, menuButtonSize, TogglePause);
            if (configurable)
            {
                Button("CONFIGURE TRICKS", pauseMenu, center, Vector2.zero, menuButtonSize, () => ShowTrickMenu(true));
                BuildTrickMenu();
            }
            Button("RESET +3s", pauseMenu, center, Vector2.down * 68, menuButtonSize, () => { TogglePause(); RequestRespawn(true); });
            if (EnableFreestyle)
            {
                string other = TimeRide ? "FreestyleSlice" : "TimeRide";
                if (Application.CanStreamedLevelBeLoaded(other))
                    Button(TimeRide ? "FREESTYLE" : "TIME RIDE", pauseMenu, center, Vector2.down * 136,
                        menuButtonSize, () => UnityEngine.SceneManagement.SceneManager.LoadScene(other));
            }
            pausePanel.SetActive(false);
        }
        void BuildTrickMenu()
        {
            trickMenu = Rect("Trick configuration", pausePanel.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Vector2 center = Vector2.one * .5f;
            Label("Title", trickMenu, "EQUIP TRICKS", center, center, Vector2.up * 228, new Vector2(520, 56), 36);
            trickInstructions = Label("Instructions", trickMenu, "", center, center,
                Vector2.up * 171, new Vector2(800, 38), 22);
            for (int i = 0; i < slotButtons.Length; i++)
            {
                int slot = i;
                slotButtons[i] = Button("", trickMenu, center, new Vector2((i - 1.5f) * 205, 99),
                    new Vector2(190, 74), () => SelectTrickSlot(slot));
            }
            var entries = AirTrickLibrary.Entries;
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                libraryButtons[i] = Button(entry.Name, trickMenu, center,
                    new Vector2((i % 4 - 1.5f) * 205, -12 - i / 4 * 69),
                    new Vector2(190, 56), () => EquipTrick(entry.Id));
            }
            Button("DONE", trickMenu, center, Vector2.down * 191, new Vector2(240, 60), () => ShowTrickMenu(false));
            ShowTrickMenu(false);
        }

        void ShowTrickMenu(bool open)
        {
            selectedSlot = -1;
            RefreshTrickMenu();
            pauseMenu.gameObject.SetActive(!open);
            trickMenu.gameObject.SetActive(open);
        }

        void SelectTrickSlot(int slot)
        {
            selectedSlot = selectedSlot == slot ? -1 : slot;
            RefreshTrickMenu();
        }

        void EquipTrick(AirTrick trick)
        {
            if (selectedSlot < 0 || !Paused) return;
            Controls.EquipTrick(selectedSlot, trick);
            RefreshTrickMenu();
        }

        void RefreshTrickMenu()
        {
            string shortcuts = "A/D TURN   W SPEED   SPACE JUMP";
            for (int i = 0; i < slotButtons.Length; i++)
            {
                var entry = AirTrickLibrary.Find(Controls.GetSlot(i));
                var key = PrototypeInput.TrickKeys[i];
                trickControls[i].AirAction = entry.Id;
                trickControls[i].GetComponentInChildren<Text>().text = entry.Caption;
                slotButtons[i].GetComponentInChildren<Text>().text = key + "\n" + entry.Name;
                slotButtons[i].image.color = i == selectedSlot ? new Color(.17f, .42f, .58f) : new Color(.56f, .10f, .29f);
                shortcuts += "   " + key + " " + entry.Name;
            }
            for (int i = 0; i < libraryButtons.Length; i++)
            {
                libraryButtons[i].interactable = selectedSlot >= 0;
                bool equipped = selectedSlot >= 0 && AirTrickLibrary.Entries[i].Id == Controls.GetSlot(selectedSlot);
                libraryButtons[i].image.color = equipped ? new Color(.17f, .42f, .58f) : new Color(.08f, .22f, .32f);
            }
            trickInstructions.text = selectedSlot < 0 ? "Choose a button, then choose a trick."
                : "Choose a trick for " + PrototypeInput.TrickKeys[selectedSlot] + ".";
            controlHelp.text = shortcuts + "   ESC PAUSE";
        }

        void BuildActionButtons()
        {
            const int size = 128;
            buttonTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            buttonTexture.wrapMode = TextureWrapMode.Clamp;
            glossTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            glossTexture.wrapMode = TextureWrapMode.Clamp;
            var gloss = new Color32[size * size];
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var xy = new Vector2((x + .5f) / size, (y + .5f) / size);
                    float light = .83f + .17f * xy.y;
                    var offset = xy - new Vector2(.34f, .73f);
                    gloss[y * size + x] = new Color(1, 1, 1, .55f * Mathf.Exp(-offset.sqrMagnitude * 17f)
                        * Mathf.Clamp01((.5f - (xy - Vector2.one * .5f).magnitude) * size));
                    pixels[y * size + x] = new Color(light, light, light,
                        Mathf.Clamp01((.5f - (xy - Vector2.one * .5f).magnitude) * size));
                }
            glossTexture.SetPixels32(gloss);
            glossTexture.Apply(false, true);
            glossSprite = Sprite.Create(glossTexture, new Rect(0, 0, size, size), Vector2.one * .5f);
            buttonTexture.SetPixels32(pixels);
            buttonTexture.Apply(false, true);
            buttonFace = Sprite.Create(buttonTexture, new Rect(0, 0, size, size), Vector2.one * .5f);
            Color pink = new Color(1f, .24f, .53f);
            if (EnableSkills)
            {
                Controls.LoadTrickSlots();
                for (int i = 0; i < trickControls.Length; i++)
                {
                    var entry = AirTrickLibrary.Find(Controls.GetSlot(i));
                    Vector2 position = TrickPositions[i];
                    trickControls[i] = RoundControl("Trick slot " + (i + 1), entry.Caption,
                        position.x, position.y, 106, pink);
                    trickControls[i].AirAction = entry.Id;
                }
            }
            RoundControl("Jump", "▲\nHOLD\nJUMP", -110, 123, 156, new Color(1f, .77f, .16f), true).IsJump = true;
            RoundControl("Brake", "×", -206, 49, 59, new Color(.18f, .25f, .54f));
        }

        PrototypeTouchControl RoundControl(string name, string caption, float x, float y, float diameter, Color tint, bool jump = false)
        {
            var rect = Rect(name, safeRoot, Vector2.right, Vector2.right, new Vector2(x, y), Vector2.one * diameter);
            var hit = rect.gameObject.AddComponent<Image>();
            hit.sprite = joystickSprite;
            hit.color = Color.clear;
            var control = rect.gameObject.AddComponent<PrototypeTouchControl>();
            control.Input = Controls;
            control.RoundHit = true;
            float face = jump ? diameter - 20 : diameter;
            Disc(rect, "Shadow", face, -5, new Color(.07f, .10f, .27f));
            if (jump)
            {
                Disc(rect, "Outer ring", diameter, 0, new Color(.30f, .88f, 1f));
                Disc(rect, "Charge track", diameter - 4, 0, new Color(.42f, .49f, .64f));
                chargeRing = Disc(rect, "Charge", diameter, 0, new Color(.26f, .9f, 1f));
                chargeRing.type = Image.Type.Filled;
                chargeRing.fillMethod = Image.FillMethod.Radial360;
                chargeRing.fillOrigin = (int)Image.Origin360.Top;
                chargeRing.fillAmount = 0;
            }
            Disc(rect, "Rim", face, 0, Color.white);
            Disc(rect, "Face", face - 8, 0, tint);
            Disc(rect, "Highlight", face - 8, 0, Color.white).sprite = glossSprite;
            var label = Label("Caption", rect, caption, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                jump ? 23 : name == "Brake" ? 38 : 19);
            label.fontStyle = FontStyle.Bold;
            label.lineSpacing = .88f;
            if (jump) label.color = new Color(.22f, .13f, .025f);
            else
            {
                var shadow = label.gameObject.AddComponent<Shadow>();
                shadow.effectDistance = new Vector2(0, -1.5f);
            }
            return control;
        }

        Image Disc(RectTransform parent, string name, float diameter, float offset, Color color)
        {
            var rect = Rect(name, parent, Vector2.one * .5f, Vector2.one * .5f, Vector2.up * offset, Vector2.one * diameter);
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = buttonFace;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        void BuildJoystick()
        {
            const int size = 64;
            joystickTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            joystickTexture.filterMode = FilterMode.Bilinear;
            joystickTexture.wrapMode = TextureWrapMode.Clamp;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float radius = new Vector2(x + .5f - size * .5f, y + .5f - size * .5f).magnitude / (size * .5f);
                    pixels[y * size + x] = new Color(1, 1, 1, Mathf.Clamp01((1f - radius) * 8f));
                }
            joystickTexture.SetPixels(pixels);
            joystickTexture.Apply(false, true);
            joystickSprite = Sprite.Create(joystickTexture, new Rect(0, 0, size, size), new Vector2(.5f, .5f));

            var zone = Rect("Floating joystick touch zone", safeRoot, Vector2.zero, new Vector2(.5f, .65f), Vector2.zero, Vector2.zero);
            var touchSurface = zone.gameObject.AddComponent<Image>();
            touchSurface.color = new Color(0, 0, 0, .001f);
            var area = Rect("Floating joystick", zone, Vector2.one * .5f, Vector2.one * .5f, Vector2.zero, new Vector2(220, 220));
            var background = area.gameObject.AddComponent<Image>();
            background.sprite = joystickSprite;
            background.color = new Color(.02f, .09f, .17f, .65f);
            background.raycastTarget = false;
            var knob = Rect("Joystick thumb", area, Vector2.one * .5f, Vector2.one * .5f, Vector2.zero, new Vector2(74, 74));
            var knobImage = knob.gameObject.AddComponent<Image>();
            knobImage.sprite = joystickSprite;
            knobImage.color = new Color(.17f, .56f, .85f, .9f);
            knobImage.raycastTarget = false;
            var joystick = zone.gameObject.AddComponent<PrototypeJoystick>();
            joystick.Input = Controls; joystick.Base = area; joystick.Thumb = knob;
            Label("Up label", area, "W", Vector2.one * .5f, Vector2.one * .5f, new Vector2(0, 125), new Vector2(120, 30), 19);
            Label("Down label", area, "S", Vector2.one * .5f, Vector2.one * .5f, new Vector2(0, -125), new Vector2(40, 30), 19);
            Label("Left label", area, "A", Vector2.one * .5f, Vector2.one * .5f, new Vector2(-125, 0), new Vector2(40, 30), 19);
            Label("Right label", area, "D", Vector2.one * .5f, Vector2.one * .5f, new Vector2(125, 0), new Vector2(40, 30), 19);
            area.gameObject.SetActive(false);
        }
        RectTransform Rect(string label, Transform parent, Vector2 min, Vector2 max, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(label, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false); rect.anchorMin = min; rect.anchorMax = max; rect.anchoredPosition = position; rect.sizeDelta = size;
            return rect;
        }
        RectTransform Panel(string label, Transform parent, Vector2 min, Vector2 max, Vector2 position, Vector2 size)
        {
            var rect = Rect(label, parent, min, max, position, size);
            rect.gameObject.AddComponent<Image>().color = new Color(.02f, .09f, .17f, .72f); return rect;
        }
        Text Label(string label, Transform parent, string value, Vector2 min, Vector2 max, Vector2 position, Vector2 size, int fontSize)
        {
            var text = Rect(label, parent, min, max, position, size).gameObject.AddComponent<Text>();
            text.font = font; text.fontSize = fontSize; text.text = value; text.color = Color.white;
            text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false; return text;
        }
        UnityEngine.UI.Button Button(string label, Transform parent, Vector2 anchor, Vector2 position, Vector2 size, UnityEngine.Events.UnityAction action)
        {
            var rect = Panel(label, parent, anchor, anchor, position, size);
            var button = rect.gameObject.AddComponent<UnityEngine.UI.Button>(); button.targetGraphic = rect.GetComponent<Image>();
            button.onClick.AddListener(action);
            Label("Text", rect, label, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 24);
            return button;
        }
        void UpdateSafeArea()
        {
            if (!safeRoot || Screen.width == 0 || Screen.height == 0) return;
            Rect area = Screen.safeArea;
            safeRoot.anchorMin = new Vector2(area.xMin / Screen.width, area.yMin / Screen.height);
            safeRoot.anchorMax = new Vector2(area.xMax / Screen.width, area.yMax / Screen.height);
        }
    }
}
