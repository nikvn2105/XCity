using System;
using System.Collections.Generic;
using UnityEngine;

namespace XCity
{
    internal enum CitizenGroup
    {
        Residential,
        Commercial,
        Industrial,
        Civic
    }

    internal sealed class CitizenTemplate
    {
        public Vector3[] Vertices;
        public Vector3[] Normals;
        public Color32[] Colors;
        public int[] Triangles;
        public byte[] PartIds;
        public Vector3[] Pivots;
        public float WalkSpeed;
        public float StrideFreq;
        public float LegSwingDeg;
        public float ArmSwingDeg;
        public float RightArmSwingScale;
        public float BaseTorsoPitch;
        public bool UsesCane;
        public CitizenGroup Group;
    }

    internal static class CitizenMeshFactory
    {
        public const byte PartTorso = 0;
        public const byte PartHead = 1;
        public const byte PartLeftArm = 2;
        public const byte PartRightArm = 3;
        public const byte PartLeftLeg = 4;
        public const byte PartRightLeg = 5;
        public const byte PartShadow = 6;

        private const int LegacyCount = 18;
        private static readonly Color32 Cream = Rgb(0xf4eee4);
        private static readonly Color32 Ink = Rgb(0x313748);
        private static readonly Color32 Navy = Rgb(0x354d72);
        private static readonly Color32 Gold = Rgb(0xf6ce49);
        private static readonly Color32 Red = Rgb(0xc23b42);
        private static readonly Color32 Leather = Rgb(0x835039);
        private static readonly Color32 Metal = Rgb(0xbacbd1);
        private static readonly Color32 Teal = Rgb(0x258d8c);

        private enum Role
        {
            School, Jogger, University, Cane, Suit, Blazer, Construction, Doctor, Police,
            Firefighter, Chef, Vendor, Courier, Engineer, Casual, Preschool, Teen, Senior,
            Teacher, Nurse, Transit, Utilities
        }

        private enum Age { Preschool, School, Teen, Adult, Senior }
        private enum Look { Crop, Braids, Waves, Ponytail, Bob, Coils, Part, SilverCrop, SilverBun, SilverWaves }

        // Stable IDs. 18–19 require an age-appropriate trip. 21–38 require the matching workplace/service.
        // 20 is the general senior template. Keep contextual IDs out of the unfiltered legacy picks.
        private static readonly (Role role, Age age, Look look)[] Archetypes =
        {
            (Role.School, Age.School, Look.Crop),             // 0
            (Role.School, Age.School, Look.Braids),           // 1
            (Role.Jogger, Age.Adult, Look.Ponytail),          // 2
            (Role.University, Age.Adult, Look.Waves),        // 3
            (Role.Cane, Age.Senior, Look.SilverCrop),         // 4
            (Role.Cane, Age.Senior, Look.SilverBun),          // 5
            (Role.Suit, Age.Adult, Look.Part),                // 6
            (Role.Blazer, Age.Adult, Look.Bob),               // 7
            (Role.Construction, Age.Adult, Look.Coils),       // 8
            (Role.Doctor, Age.Adult, Look.Ponytail),          // 9
            (Role.Police, Age.Adult, Look.Crop),              // 10
            (Role.Firefighter, Age.Adult, Look.Braids),       // 11
            (Role.Chef, Age.Adult, Look.Part),                // 12
            (Role.Vendor, Age.Adult, Look.Bob),               // 13
            (Role.Courier, Age.Adult, Look.Waves),            // 14
            (Role.Engineer, Age.Adult, Look.Ponytail),        // 15
            (Role.Casual, Age.Adult, Look.Part),              // 16
            (Role.Casual, Age.Adult, Look.Coils),             // 17
            (Role.Preschool, Age.Preschool, Look.Coils),      // 18
            (Role.Teen, Age.Teen, Look.Waves),                // 19
            (Role.Senior, Age.Senior, Look.SilverWaves),       // 20
            (Role.Teacher, Age.Adult, Look.Bob),              // 21
            (Role.Nurse, Age.Adult, Look.Crop),               // 22
            (Role.Transit, Age.Adult, Look.Coils),            // 23
            (Role.Utilities, Age.Adult, Look.Ponytail),       // 24
            (Role.Construction, Age.Adult, Look.Braids),      // 25
            (Role.Doctor, Age.Adult, Look.Part),              // 26
            (Role.Police, Age.Adult, Look.Ponytail),          // 27
            (Role.Firefighter, Age.Adult, Look.Waves),        // 28
            (Role.Chef, Age.Adult, Look.Bob),                 // 29
            (Role.Vendor, Age.Adult, Look.Coils),             // 30
            (Role.Courier, Age.Adult, Look.Braids),           // 31
            (Role.Engineer, Age.Adult, Look.Crop),            // 32
            (Role.Teacher, Age.Adult, Look.Waves),            // 33
            (Role.Nurse, Age.Adult, Look.Ponytail),           // 34
            (Role.Transit, Age.Adult, Look.Bob),              // 35
            (Role.Utilities, Age.Adult, Look.Coils),          // 36
            (Role.Suit, Age.Adult, Look.Braids),              // 37
            (Role.Blazer, Age.Adult, Look.Coils)              // 38
        };

        internal static int ArchetypeCount => Archetypes.Length;

        private static class Cache
        {
            internal static readonly CitizenTemplate[] All = BuildCatalog();
            internal static readonly CitizenTemplate[][] ByGroup = BuildLegacyGroups();
        }

        public static CitizenTemplate PickForGroup(System.Random rng, CitizenGroup group)
        {
            if (rng.Next(100) < 65)
            {
                CitizenTemplate[] groupList = Cache.ByGroup[(int)group];
                if (groupList.Length > 0)
                    return groupList[rng.Next(groupList.Length)];
            }
            return Cache.All[rng.Next(LegacyCount)];
        }

        internal static CitizenTemplate PickLeisure(System.Random rng)
        {
            CitizenTemplate[] residents = Cache.ByGroup[(int)CitizenGroup.Residential];
            return residents[rng.Next(residents.Length)];
        }

        internal static CitizenTemplate GetArchetype(int index) => Cache.All[index];

        private static CitizenTemplate[][] BuildLegacyGroups()
        {
            var groups = new CitizenTemplate[4][];
            for (int group = 0; group < groups.Length; group++)
            {
                var templates = new List<CitizenTemplate>();
                for (int i = 0; i < LegacyCount; i++)
                {
                    var template = Cache.All[i];
                    if ((int)template.Group == group || (template.Group == CitizenGroup.Civic && group <= (int)CitizenGroup.Commercial))
                        templates.Add(template);
                }
                groups[group] = templates.ToArray();
            }
            return groups;
        }

        private static CitizenTemplate[] BuildCatalog()
        {
            var result = new CitizenTemplate[ArchetypeCount];
            var builder = new MeshBuilder();
            var mesh = new Mesh();
            try
            {
                for (int i = 0; i < result.Length; i++)
                {
                    var (role, age, look) = Archetypes[i];
                    builder.Clear();
                    result[i] = BuildRig(builder, mesh, role, age, look);
                }
            }
            finally
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(mesh);
                else UnityEngine.Object.DestroyImmediate(mesh);
            }
            return result;
        }

        private static CitizenTemplate BuildRig(MeshBuilder b, Mesh mesh, Role role, Age age, Look look)
        {
            var (skin, hair, shoulderScale, waistScale, heightScale) = Appearance(look);
            var (shirt, sleeves, pants, shoes, group) = Clothes(role, look);
            var (legs, torso, head, width, arm, lean, speed, freq, legSwing, armSwing) = age switch
            {
                Age.Preschool => (.098f, .133f, .118f, .128f, .111f, .008f, .85f, 9.4f, 27f, 29f),
                Age.School => (.144f, .158f, .125f, .146f, .138f, .010f, 1.23f, 9.6f, 34f, 34f),
                Age.Teen => (.205f, .178f, .128f, .163f, .169f, .021f, 1.29f, 8.4f, 33f, 29f),
                Age.Senior => (.202f, .197f, .125f, .179f, .164f, .038f, .98f, 6.1f, 23f, 21f),
                _ => (.242f, .213f, .127f, .191f, .196f, .007f, 1.12f, 7.4f, 30f, 27f)
            };
            if (role == Role.Jogger)
                (lean, speed, freq, legSwing, armSwing) = (.037f, 1.95f, 10.6f, 43f, 46f);
            if (role == Role.Cane)
                (lean, speed, freq, legSwing, armSwing) = (.054f, .72f, 5.4f, 17f, 18f);
            if (role == Role.Courier)
                (speed, freq, legSwing) = (1.28f, 8f, 34f);

            float rightSwing = role switch
            {
                Role.Cane => .27f,
                Role.Suit or Role.Blazer or Role.Teacher or Role.Vendor => .34f,
                Role.Construction or Role.Doctor or Role.Engineer or Role.Nurse or Role.Transit or Role.Utilities => .42f,
                _ => 1f
            };

            legs *= heightScale;
            torso *= heightScale;
            arm *= heightScale;
            float shoulders = width * shoulderScale;
            float waist = width * waistScale;
            float depth = width * .60f;
            float hipX = waist * .27f;
            float shoulderY = legs + torso * .88f;
            float shoulderX = shoulders * .5f + width * .052f;
            var hips = new Vector3(0f, legs, 0f);
            var neck = new Vector3(0f, legs + torso, lean);
            var pivots = new[]
            {
                hips, neck,
                new Vector3(-shoulderX, shoulderY, lean * .88f),
                new Vector3(shoulderX, shoulderY, lean * .88f),
                new Vector3(-hipX, legs, 0f),
                new Vector3(hipX, legs, 0f),
                Vector3.zero
            };
            var ends = new int[pivots.Length];

            // Set the lean in the rig so the collar, head, sleeves and backpack share the same posture on both render paths.
            AddTaper(b, hips - Vector3.up * .014f, neck, waist, depth, shoulders, depth * .90f, shirt);
            AddTorsoDetails(b, role, look, hips, torso, shoulders, depth, lean);
            ends[PartTorso] = b.VertexCount;

            AddHead(b, role, look, neck, head, skin, hair);
            ends[PartHead] = b.VertexCount;

            float sleeveWidth = width * .322f;
            AddArm(b, pivots[PartLeftArm], arm, sleeveWidth, sleeves, skin, role == Role.Jogger ? .040f : .009f);
            ends[PartLeftArm] = b.VertexCount;
            float handReach = rightSwing < .9f || role == Role.Jogger ? .039f : .009f;
            Vector3 hand = AddArm(b, pivots[PartRightArm], arm, sleeveWidth, sleeves, skin, handReach);
            AddHandProp(b, role, hand, sleeves);
            ends[PartRightArm] = b.VertexCount;

            AddLeg(b, pivots[PartLeftLeg], legs, waist * .47f, pants, shoes);
            ends[PartLeftLeg] = b.VertexCount;
            AddLeg(b, pivots[PartRightLeg], legs, waist * .47f, pants, shoes);
            ends[PartRightLeg] = b.VertexCount;

            var center = new Vector3(0f, .01f, 0f);
            var shadowCore = Rgb(0x262c34);
            var shadowEdge = Rgb(0x3d444b);
            for (int i = 0; i < 8; i++)
            {
                float a = i * (Mathf.PI / 4f);
                float next = (i + 1) * (Mathf.PI / 4f);
                var p = center + new Vector3(Mathf.Cos(a) * width * .73f, 0f, Mathf.Sin(a) * width * .87f);
                var q = center + new Vector3(Mathf.Cos(next) * width * .73f, 0f, Mathf.Sin(next) * width * .87f);
                b.AddTriangleColors(center, q, p, shadowCore, shadowEdge, shadowEdge, Vector3.up);
            }
            ends[PartShadow] = b.VertexCount;

            b.ApplyTo(mesh);
            var partIds = new byte[b.VertexCount];
            for (byte part = 0; part < ends.Length; part++)
            {
                int start = part == 0 ? 0 : ends[part - 1];
                for (int i = start; i < ends[part]; i++) partIds[i] = part;
            }

            var template = new CitizenTemplate
            {
                Vertices = mesh.vertices,
                Normals = mesh.normals,
                Colors = mesh.colors32,
                Triangles = mesh.triangles,
                PartIds = partIds,
                Pivots = pivots,
                WalkSpeed = speed,
                StrideFreq = freq,
                LegSwingDeg = legSwing,
                ArmSwingDeg = armSwing,
                RightArmSwingScale = rightSwing,
                BaseTorsoPitch = 0f,
                UsesCane = role == Role.Cane,
                Group = group
            };
            CheckGeometry(template);
            return template;
        }

        private static (Color32 skin, Color32 hair, float shoulders, float waist, float height) Appearance(Look look) => look switch
        {
            Look.Crop => (Rgb(0xd89d70), Rgb(0x30262b), 1.02f, .86f, 1.02f),
            Look.Braids => (Rgb(0xaf734d), Rgb(0x382a32), .96f, .93f, .99f),
            Look.Waves => (Rgb(0xefbc91), Rgb(0x694335), .95f, .83f, 1f),
            Look.Ponytail => (Rgb(0xcd8f64), Rgb(0x4d302c), .94f, .86f, 1.01f),
            Look.Bob => (Rgb(0xf1c9aa), Rgb(0x735046), .91f, .94f, .96f),
            Look.Coils => (Rgb(0x9d613e), Rgb(0x2e252a), 1.08f, .99f, 1.04f),
            Look.Part => (Rgb(0xe5aa7e), Rgb(0x513932), 1.05f, .90f, 1.03f),
            Look.SilverCrop => (Rgb(0xe8b285), Rgb(0xc4c4bc), 1f, .91f, 1f),
            Look.SilverBun => (Rgb(0xbe8059), Rgb(0xe0dbd1), .92f, .96f, .94f),
            _ => (Rgb(0xa36c50), Rgb(0xb7bbbf), 1.02f, .97f, 1.02f)
        };

        private static (Color32 shirt, Color32 sleeves, Color32 pants, Color32 shoes, CitizenGroup group)
            Clothes(Role role, Look look)
        {
            var (shirt, pants, group) = role switch
            {
                Role.School => (Cream, Navy, CitizenGroup.Residential),
                Role.Jogger => (Rgb(0x169dc2), Ink, CitizenGroup.Residential),
                Role.University => (Rgb(0xd79736), Navy, CitizenGroup.Commercial),
                Role.Cane => (look == Look.SilverBun ? Rgb(0x946385) : Rgb(0xaa8c64), Ink, CitizenGroup.Residential),
                Role.Suit => (Navy, Navy, CitizenGroup.Commercial),
                Role.Blazer => (Rgb(0x4d526c), Rgb(0x386e71), CitizenGroup.Commercial),
                Role.Construction => (Rgb(0xe57625), Navy, CitizenGroup.Industrial),
                Role.Doctor => (Cream, Rgb(0x407d9c), CitizenGroup.Civic),
                Role.Police => (Rgb(0x41664c), Rgb(0x2e4e41), CitizenGroup.Civic),
                Role.Firefighter => (Rgb(0xa64b39), Ink, CitizenGroup.Civic),
                Role.Chef => (Cream, Ink, CitizenGroup.Commercial),
                Role.Vendor => (Rgb(0x388b72), Ink, CitizenGroup.Commercial),
                Role.Courier => (Rgb(0x2c9c52), Ink, CitizenGroup.Commercial),
                Role.Engineer => (Rgb(0x456caa), Navy, CitizenGroup.Industrial),
                Role.Preschool => (Rgb(0xf2ac42), Rgb(0x658aab), CitizenGroup.Residential),
                Role.Teen => (Rgb(0x7561a6), Rgb(0x4e618a), CitizenGroup.Residential),
                Role.Senior => (Rgb(0x709474), Rgb(0x63564b), CitizenGroup.Residential),
                Role.Teacher => (Rgb(0x995460), Rgb(0x544c65), CitizenGroup.Civic),
                Role.Nurse => (Teal, Rgb(0x326b7c), CitizenGroup.Civic),
                Role.Transit => (Rgb(0x673e61), Ink, CitizenGroup.Commercial),
                Role.Utilities => (Rgb(0x2e778e), Navy, CitizenGroup.Industrial),
                _ => (look == Look.Part ? Rgb(0xc55c51) : Rgb(0x4aa38e), Navy, CitizenGroup.Residential)
            };
            return (shirt, role == Role.Construction ? Navy : shirt, pants,
                role == Role.Jogger ? Rgb(0xef7d3c) : Ink, group);
        }

        private static void AddTorsoDetails(MeshBuilder b, Role role, Look look, Vector3 hip,
            float h, float width, float depth, float lean)
        {
            Vector3 Chest(float y) => hip + new Vector3(0f, h * y, lean * y);
            void Front(float x, float y, float w, float length, Color32 c, float offset = .001f)
            {
                float low = h * y - length * .5f;
                float high = h * y + length * .5f;
                Vector3 Corner(float dx, float dy)
                {
                    float t = (dy + .014f) / (h + .014f);
                    return hip + new Vector3(x + dx, dy, depth * (.5f - .05f * t) + lean * t + offset);
                }
                b.AddQuad(Corner(-w * .5f, low), Corner(w * .5f, low),
                    Corner(w * .5f, high), Corner(-w * .5f, high), Vector3.forward, c);
            }
            void Pack(Color32 color, Color32 flap, float w, float d)
            {
                Vector3 back = Chest(.59f) + Vector3.back * (depth * .41f + d * .34f);
                b.AddBox(back, new Vector3(width * w, h * .72f, d), color, flap, bottom: true);
            }

            switch (role)
            {
                case Role.School:
                case Role.Preschool:
                    Front(0f, .78f, width * .49f, h * .17f, role == Role.School ? Red : Cream);
                    Pack(look == Look.Braids ? Rgb(0xc2628c) : Rgb(0x3b78b6), Cream, .84f, .073f);
                    break;
                case Role.University:
                    Box(b, Chest(.24f), -width * .51f, 0f, -.025f, .067f, .106f, .119f, Leather);
                    Front(-.026f, .61f, .025f, h * .52f, Leather);
                    break;
                case Role.Teen:
                    Box(b, Chest(.89f), 0f, 0f, -.036f, width * .82f, .063f, .099f, Rgb(0x554785));
                    Front(0f, .30f, width * .59f, .031f, Rgb(0x9e8dcc));
                    break;
                case Role.Suit:
                case Role.Blazer:
                case Role.Doctor:
                case Role.Teacher:
                    Front(0f, .67f, width * .36f, h * .48f, role == Role.Doctor ? Teal : Cream);
                    if (role == Role.Suit) Front(0f, .61f, .021f, .079f, Red, .006f);
                    if (role == Role.Doctor)
                        Box(b, Chest(.045f), 0f, 0f, 0f, width * .94f, .071f, depth * .93f, Cream);
                    break;
                case Role.Construction:
                case Role.Firefighter:
                case Role.Utilities:
                    Color32 stripe = role == Role.Construction ? Metal : Gold;
                    Box(b, Chest(.28f), 0f, 0f, 0f, width * 1.01f, .031f, depth * 1.035f, stripe);
                    if (role == Role.Firefighter)
                        b.AddCylinder(Chest(.18f) + Vector3.back * (depth * .58f), .040f, .037f, h * .71f, 6, Ink, true, Metal);
                    if (role == Role.Utilities)
                        Pack(Rgb(0x475264), Gold, .72f, .065f);
                    break;
                case Role.Police:
                    Box(b, Chest(.13f), 0f, 0f, 0f, width * .96f, .030f, depth * 1.03f, Ink);
                    Front(.046f, .73f, .036f, .031f, Gold);
                    break;
                case Role.Chef:
                    Front(0f, .43f, width * .73f, h * .67f, Rgb(0xbbc4cc));
                    Front(0f, .87f, .054f, .029f, Red);
                    break;
                case Role.Courier:
                    Pack(Rgb(0x228647), Cream, 1.02f, .128f);
                    break;
                case Role.Nurse:
                    Front(.040f, .71f, .055f, .038f, Cream);
                    break;
                case Role.Transit:
                    Front(0f, .75f, .050f, .052f, Gold);
                    break;
                case Role.Senior:
                    Front(0f, .62f, .037f, .125f, Rgb(0xe1c398));
                    break;
            }
        }

        private static void AddHead(MeshBuilder b, Role role, Look look, Vector3 neck, float height,
            Color32 skin, Color32 hair)
        {
            float r = height * .53f;
            var face = neck - Vector3.up * .012f;
            int start = b.VertexCount;
            b.AddCylinder(face, r * .78f, r, height * .82f, 6, Shade(skin, .87f), skin, true, skin);
            b.ScaleVertices(start, face, new Vector3(.95f, 1f, 1.06f));

            var crown = face + Vector3.up * (height * .66f);
            float rise = look is Look.Coils or Look.Waves ? .052f : .038f;
            b.AddCylinder(crown, r * 1.025f, r * .82f, rise, 6, hair, true, Shade(hair, 1.13f));

            switch (look)
            {
                case Look.Braids:
                    Box(b, crown, -r * .77f, -.037f, -.034f, .032f, .082f, .040f, hair);
                    Box(b, crown, r * .77f, -.037f, -.034f, .032f, .082f, .040f, hair);
                    break;
                case Look.Ponytail:
                case Look.SilverBun:
                    b.AddCylinder(crown + new Vector3(0f, -.042f, -.064f), .027f, .039f, .070f, 6, hair, true, Shade(hair, 1.13f));
                    break;
                case Look.Bob:
                case Look.SilverWaves:
                    Box(b, crown, 0f, -.023f, -.043f, r * 1.64f, .067f, .048f, hair);
                    break;
                case Look.Part:
                    Box(b, crown, -.027f, .021f, .013f, .061f, .033f, .078f, Shade(hair, 1.13f));
                    break;
            }

            Vector3 hat = crown + Vector3.up * .028f;
            void Cap(Color32 color, Color32 brim, float radius, float peak, float visorZ)
            {
                b.AddCylinder(hat, radius, radius * .80f, peak, 6, color, true, Shade(color, 1.10f));
                Box(b, hat, 0f, -.002f, visorZ, radius * 1.67f, .016f, .080f, brim);
            }

            switch (role)
            {
                case Role.School when look == Look.Crop:
                    Cap(Gold, Gold, r * 1.07f, .033f, .057f);
                    break;
                case Role.Preschool:
                    Cap(Red, Cream, r * 1.18f, .039f, .044f);
                    break;
                case Role.Jogger:
                    Box(b, crown, 0f, -.006f, .003f, r * 2.06f, .019f, r * 1.85f, Rgb(0xf48c43));
                    break;
                case Role.Construction:
                    Cap(Gold, Gold, .083f, .049f, .061f);
                    break;
                case Role.Police:
                    Cap(Rgb(0x2d5443), Ink, .079f, .038f, .061f);
                    Box(b, hat, 0f, .015f, .067f, .031f, .022f, .015f, Gold);
                    break;
                case Role.Firefighter:
                    Cap(Red, Red, .094f, .057f, -.062f);
                    break;
                case Role.Chef:
                    b.AddCylinder(hat, .062f, .085f, .107f, 7, Rgb(0xd8d8cf), Cream, true, Cream);
                    break;
                case Role.Vendor:
                    b.AddCylinder(hat + Vector3.down * .012f, .149f, .030f, .072f, 8,
                        Rgb(0xb78b4d), Rgb(0xe9c88b), true, Cream);
                    break;
                case Role.Courier:
                    Cap(Rgb(0x248044), Cream, .082f, .045f, .057f);
                    break;
                case Role.Engineer:
                    Cap(Cream, Rgb(0xabc7d5), .086f, .045f, .057f);
                    break;
                case Role.Nurse:
                    b.AddCylinder(hat, .075f, .068f, .039f, 6, Rgb(0x97d7ca), true, Cream);
                    break;
                case Role.Transit:
                    Cap(Rgb(0x713e63), Ink, .078f, .029f, .061f);
                    break;
                case Role.Utilities:
                    Cap(Rgb(0x37b3bd), Navy, .087f, .051f, .056f);
                    break;
            }
        }

        private static Vector3 AddArm(MeshBuilder b, Vector3 shoulder, float length, float width,
            Color32 sleeve, Color32 skin, float reach)
        {
            var cuff = shoulder + new Vector3(0f, -length * .56f, reach * .27f);
            var hand = shoulder + new Vector3(0f, -length, reach);
            AddTaper(b, cuff - Vector3.up * .006f, shoulder + Vector3.up * .007f,
                width * .81f, width * .87f, width, width * 1.07f, sleeve);
            AddTaper(b, hand - Vector3.up * .015f, cuff + Vector3.up * .002f,
                width * .66f, width * .71f, width * .73f, width * .81f, skin, bottomCap: true);
            return hand;
        }

        private static void AddHandProp(MeshBuilder b, Role role, Vector3 hand, Color32 sleeve)
        {
            switch (role)
            {
                case Role.Cane:
                    float shaftLength = hand.y - .019f;
                    Box(b, hand, .012f, -shaftLength * .5f, .026f, .022f, shaftLength, .023f, Leather);
                    Box(b, hand, .010f, 0f, .011f, .031f, .025f, .064f, Leather);
                    break;
                case Role.Suit:
                case Role.Blazer:
                    Box(b, hand, .020f, -.025f, .008f, .027f, .060f, .044f, Leather);
                    Box(b, hand, .025f, -.085f, .009f, .062f, .093f, .133f, Leather);
                    break;
                case Role.Construction:
                    Box(b, hand, 0f, 0f, .030f, .024f, .024f, .122f, Leather);
                    Box(b, hand, 0f, .003f, .087f, .069f, .039f, .033f, Ink);
                    break;
                case Role.Doctor:
                case Role.Teacher:
                case Role.Engineer:
                    Color32 cover = role == Role.Doctor ? Metal : role == Role.Teacher ? Navy : Ink;
                    Box(b, hand, .022f, -.028f, .025f, .039f, .121f, .120f, cover);
                    Box(b, hand, .043f, -.028f, .025f, .008f, .097f, .092f, role == Role.Engineer ? Teal : Cream);
                    break;
                case Role.Vendor:
                    b.AddCylinder(hand + new Vector3(.027f, -.080f, .011f), .045f, .065f, .062f, 6,
                        Leather, Rgb(0xc59456), true, Rgb(0x78a653));
                    Box(b, hand, .019f, -.012f, .015f, .033f, .036f, .083f, Leather);
                    break;
                case Role.Nurse:
                case Role.Transit:
                    Box(b, hand, .019f, -.036f, .006f, .072f, .083f, .104f, role == Role.Nurse ? Cream : Ink);
                    Box(b, hand, .019f, -.008f, .013f, .034f, .025f, .095f, sleeve);
                    break;
                case Role.Utilities:
                    Box(b, hand, 0f, 0f, .033f, .026f, .025f, .131f, Metal);
                    Box(b, hand, 0f, 0f, .086f, .083f, .025f, .028f, Metal);
                    Box(b, hand, -.030f, 0f, .107f, .021f, .025f, .035f, Metal);
                    Box(b, hand, .030f, 0f, .107f, .021f, .025f, .035f, Metal);
                    break;
            }
        }

        private static void AddLeg(MeshBuilder b, Vector3 hip, float length, float width, Color32 pants, Color32 shoes)
        {
            float sole = length * .185f;
            var ankle = new Vector3(hip.x, sole * .79f, 0f);
            AddTaper(b, ankle, hip + Vector3.up * .013f, width * .71f, width * .82f, width, width * 1.06f, pants);
            b.AddBox(new Vector3(hip.x, sole * .5f, width * .20f),
                new Vector3(width * .90f, sole, width * 1.24f), Shade(shoes, .91f), Shade(shoes, 1.13f), bottom: true);
        }

        private static void AddTaper(MeshBuilder b, Vector3 from, Vector3 to, float fromWidth, float fromDepth,
            float toWidth, float toDepth, Color32 c, bool bottomCap = false)
        {
            var bottom = new[]
            {
                from + new Vector3(-fromWidth * .5f, 0f, fromDepth * .5f),
                from + new Vector3(fromWidth * .5f, 0f, fromDepth * .5f),
                from + new Vector3(fromWidth * .5f, 0f, -fromDepth * .5f),
                from + new Vector3(-fromWidth * .5f, 0f, -fromDepth * .5f)
            };
            var top = new[]
            {
                to + new Vector3(-toWidth * .5f, 0f, toDepth * .5f),
                to + new Vector3(toWidth * .5f, 0f, toDepth * .5f),
                to + new Vector3(toWidth * .5f, 0f, -toDepth * .5f),
                to + new Vector3(-toWidth * .5f, 0f, -toDepth * .5f)
            };
            Color32 low = Shade(c, .84f);
            for (int i = 0; i < 4; i++)
            {
                int next = (i + 1) % 4;
                Vector3 outward = (bottom[i] + bottom[next]) * .5f - from;
                b.AddQuadColors(bottom[i], bottom[next], top[next], top[i], low, low, c, c, outward);
            }
            b.AddQuad(top[0], top[1], top[2], top[3], Vector3.up, Shade(c, 1.08f));
            if (bottomCap) b.AddQuad(bottom[0], bottom[1], bottom[2], bottom[3], Vector3.down, low);
        }

        private static void Box(MeshBuilder b, Vector3 origin, float x, float y, float z, float w, float h, float d, Color32 c) =>
            b.AddBox(origin + new Vector3(x, y, z), new Vector3(w, h, d), c, Shade(c, 1.08f));

        private static Color32 Rgb(uint rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        private static Color32 Shade(Color32 c, float factor) => new Color32(
            (byte)Mathf.Min(255f, c.r * factor), (byte)Mathf.Min(255f, c.g * factor),
            (byte)Mathf.Min(255f, c.b * factor), c.a);

        [System.Diagnostics.Conditional("UNITY_ASSERTIONS")]
        private static void CheckGeometry(CitizenTemplate template)
        {
            var vertices = template.Vertices;
            Vector3[] normals = template.Normals;
            byte[] parts = template.PartIds;
            var soleY = new[] { float.PositiveInfinity, float.PositiveInfinity };
            for (int i = 0; i < vertices.Length; i++)
            {
                byte part = parts[i];
                if (part == PartLeftLeg || part == PartRightLeg)
                    soleY[part - PartLeftLeg] = Mathf.Min(soleY[part - PartLeftLeg], vertices[i].y);
            }
            Debug.Assert(Mathf.Abs(soleY[0]) < .0001f && Mathf.Abs(soleY[1]) < .0001f, "Citizen soles must rest on the ground.");

            int[] triangles = template.Triangles;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                Debug.Assert((uint)a < vertices.Length && (uint)b < vertices.Length && (uint)c < vertices.Length,
                    "Citizen triangle index out of range.");
                Vector3 facing = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
                Debug.Assert(parts[a] == parts[b] && parts[b] == parts[c], "A citizen triangle must move with one pivot.");
                Debug.Assert(Vector3.Dot(facing, normals[a]) > 0f, "Citizen triangle winding must match its normal.");
            }
        }
    }
}
