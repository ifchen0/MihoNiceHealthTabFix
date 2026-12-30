using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace NiceHealthTabPatch
{
    /// <summary>
    /// Keeps weapons drawn by Miho from floating above things that should cover the pawn, such as tree canopies.
    /// </summary>
    /// <remarks>
    /// Miho replaces vanilla's weapon drawing for every pawn, not only its own race. A carried weapon facing south or
    /// east is raised by 0.3, almost a whole altitude layer (0.366). Facing west and while aiming it is not raised.
    /// The 0.3 is cut to a sliver that still sorts the blade over its sheath. Facing north (behind the pawn) is unchanged.
    /// Miho's own melee weapons carry heights of up to 1 in their defs. Those are lowered only as far as they still
    /// sort in front of Miho's own tail and hair, which are drawn high as well.
    /// </remarks>
    [StaticConstructorOnStartup]
    public static class MihoWeaponHeight
    {
        private const float Raise = 0.3f, LoweredRaise = 0.002f;
        private const float DefMin = 0.5f, DefMax = 1f;

        // What a def height of 1 becomes. The parts of Miho each facing has to stay in front of set the limit:
        // north the tail (0.572), east and west the back hair (0.7, blade def height 0.8), south only the clothes.
        private static readonly Dictionary<string, float> LoweredMax = new Dictionary<string, float>
        {
            { "northOffset", 0.545f }, { "eastOffset", 0.72f }, { "southOffset", 0.51f }, { "westOffset", 0.72f },
        };

        static MihoWeaponHeight()
        {
            MethodInfo draw = AccessTools.Method("SYS.DrawEquipment_WeaponBackPatch:DrawEquipmentPrefix");
            if (draw == null)
                return;
            new Harmony("ifchen0.nicehealthtabpatch").Patch(draw,
                transpiler: new HarmonyMethod(typeof(MihoWeaponHeight), nameof(DropRaise)));
            LowerDefs();
        }

        private static IEnumerable<CodeInstruction> DropRaise(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            List<CodeInstruction> raises = code.FindAll(c => c.opcode == OpCodes.Ldc_R4 && (float)c.operand == Raise);
            // South and east. Anything else means Miho changed the method, so it is left alone.
            if (raises.Count == 2)
                raises.ForEach(c => c.operand = LoweredRaise);
            else
                Log.Warning($"[NiceHealthTabPatch] Miho's weapon drawing has changed ({raises.Count} raised positions instead of 2), leaving it as it is.");
            return code;
        }

        private static void LowerDefs()
        {
            Type weapon = AccessTools.TypeByName("SYS.CompProperties_WeaponExtention");
            Type sheath = AccessTools.TypeByName("SYS.CompProperties_Sheath");
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (def.comps == null)
                    continue;
                foreach (CompProperties props in def.comps)
                {
                    Type type = props.GetType();
                    if (type != weapon && type != sheath)
                        continue;
                    foreach (KeyValuePair<string, float> facing in LoweredMax)
                        Lower(props, AccessTools.Field(type, facing.Key), facing.Value);
                }
            }
        }

        private static void Lower(CompProperties props, FieldInfo facing, float max)
        {
            // SYS.Offset is a struct: change the boxed copy, then store it back.
            object offset = facing.GetValue(props);
            FieldInfo positionField = AccessTools.Field(offset.GetType(), "position");
            var position = (Vector3)positionField.GetValue(offset);
            if (position.y <= DefMin)
                return;
            position.y = Mathf.Lerp(DefMin, max, Mathf.InverseLerp(DefMin, DefMax, position.y));
            positionField.SetValue(offset, position);
            facing.SetValue(props, offset);
        }
    }
}
