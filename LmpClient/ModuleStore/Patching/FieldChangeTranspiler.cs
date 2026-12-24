using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using LmpClient.Events;
using LmpClient.Extensions;
using LmpClient.ModuleStore.Structures;
using UnityEngine;

namespace LmpClient.ModuleStore.Patching
{
    public class FieldChangeTranspiler
    {
        private static readonly MethodInfo StringEqualsMethod = AccessTools.Method(typeof(string), nameof(string.Equals), new[] { typeof(string), typeof(string) });
        private static readonly MethodInfo ObjectEqualsMethod = AccessTools.Method(typeof(object), nameof(object.Equals), new[] { typeof(object), typeof(object) });

        private readonly ModuleDefinition _definition;
        private readonly ILGenerator _generator;
        private readonly MethodBase _originalMethod;
        private readonly List<CodeInstruction> _codes;
        private readonly List<FieldInfo> _resolvedFields = new List<FieldInfo>();

        /// <summary>
        /// Maps each resolved field index (0.._resolvedFields.Count - 1) to its backup local variable builder.
        /// </summary>
        private readonly List<LocalBuilder> _backupLocals = new List<LocalBuilder>();

        private int LastIndex => _codes.Count - 1;

        /// <summary>
        /// Creates the static references and init the transpiler
        /// </summary>
        public FieldChangeTranspiler(ILGenerator generator,
            MethodBase originalMethod, List<CodeInstruction> codes)
        {
            if (originalMethod?.DeclaringType != null)
                FieldModuleStore.CustomizedModuleBehaviours.TryGetValue(originalMethod.DeclaringType.Name, out _definition);

            _generator = generator;
            _originalMethod = originalMethod;
            _codes = codes;

            if (_definition?.Fields != null && _originalMethod?.DeclaringType != null)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var fieldDef in _definition.Fields)
                {
                    if (fieldDef == null || string.IsNullOrEmpty(fieldDef.FieldName) || !seen.Add(fieldDef.FieldName))
                        continue;

                    var field = AccessTools.Field(_originalMethod.DeclaringType, fieldDef.FieldName);
                    if (field == null || field.IsStatic)
                    {
                        LunaLog.LogWarning($"[LMP]: Field '{fieldDef.FieldName}' not found as instance field in module {_originalMethod.DeclaringType.Name}; skipping.");
                        continue;
                    }

                    _resolvedFields.Add(field);
                }
            }
        }

        /// <summary>
        /// This is black magic. By using opcodes we store all the fields that we are tracking into local variables at the beginning of the method.
        /// Then, after the method has run, we compare the current values against the stored ones and we trigger the onPartModuleFieldChanged event
        /// </summary>
        public IEnumerable<CodeInstruction> Transpile()
        {
            if (_resolvedFields.Count == 0 || _codes == null || _codes.Count == 0 || _codes[_codes.Count - 1].opcode != OpCodes.Ret)
                return _codes;

            TranspileBackupFields();
            TranspileEvaluations();

            return _codes.AsEnumerable();
        }

        /// <summary>
        /// Here we make a backup of all the tracked fields at the BEGINNING of the function.
        /// </summary>
        private void TranspileBackupFields()
        {
            for (var i = 0; i < _resolvedFields.Count; i++)
            {
                var field = _resolvedFields[i];
                var localVar = _generator.DeclareLocal(field.FieldType);
                _backupLocals.Add(localVar);

                _codes.Insert(0, new CodeInstruction(OpCodes.Ldarg_0));
                _codes.Insert(1, new CodeInstruction(OpCodes.Ldfld, field));
                _codes.Insert(2, CreateStloc(localVar));
            }
        }

        private void TranspileEvaluations()
        {
            var startComparisonInstructions = new List<CodeInstruction>();
            var jmpInstructions = new List<CodeInstruction>();

            for (var i = 0; i < _resolvedFields.Count; i++)
            {
                var field = _resolvedFields[i];
                var backupLocal = _backupLocals[i];
                var fieldType = field.FieldType;

                var startInstruction = CreateLdloc(backupLocal);
                _codes.Insert(LastIndex, startInstruction);

                // If we are inserting the first field, redirect all existing returns toward this check so every exit path runs the checks.
                if (i == 0)
                {
                    RedirectExistingReturns(_codes, startInstruction);
                }
                else
                {
                    startComparisonInstructions.Add(startInstruction);
                }

                // Emit type-safe inequality check leaving bool (true if changed) on top of the stack.
                if (fieldType == typeof(Quaternion))
                {
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldarg_0));
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldfld, field));
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(Quaternion), "op_Inequality")));
                }
                else if (fieldType == typeof(Vector2))
                {
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldarg_0));
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldfld, field));
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(Vector2), "op_Inequality")));
                }
                else if (fieldType == typeof(Vector3))
                {
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldarg_0));
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldfld, field));
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(Vector3), "op_Inequality")));
                }
                else if (fieldType == typeof(string))
                {
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldarg_0));
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldfld, field));
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Call, StringEqualsMethod));
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldc_I4_0));
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ceq));
                }
                else if (fieldType.IsPrimitive || fieldType.IsEnum)
                {
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldarg_0));
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldfld, field));
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ceq));
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldc_I4_0));
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ceq));
                }
                else if (fieldType.IsValueType)
                {
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Box, fieldType));
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldarg_0));
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldfld, field));
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Box, fieldType));
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Call, ObjectEqualsMethod));
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldc_I4_0));
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ceq));
                }
                else
                {
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldarg_0));
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldfld, field));
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Call, ObjectEqualsMethod));
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldc_I4_0));
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ceq));
                }

                // Always use long-form Brfalse to avoid short-branch overflow on large mod methods.
                if (i == _resolvedFields.Count - 1)
                {
                    if (!_codes[LastIndex].labels.Any())
                    {
                        _codes[LastIndex].labels.Add(_generator.DefineLabel());
                    }
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Brfalse, _codes[LastIndex].labels[0]));
                }
                else
                {
                    var jmpInstruction = new CodeInstruction(OpCodes.Brfalse);
                    _codes.Insert(LastIndex, jmpInstruction);
                    jmpInstructions.Add(jmpInstruction);
                }

                LoadFunctionByFieldType(fieldType);

                // Push arguments for PartModuleEvent.onPartModuleXXXFieldChanged.Fire(this, fieldName, newValue[, enumStr])
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldarg_0));
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldstr, field.Name));
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldarg_0));
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldfld, field));

                if (fieldType.IsEnum)
                {
                    var underlying = Enum.GetUnderlyingType(fieldType);
                    if (underlying == typeof(long) || underlying == typeof(ulong))
                        _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Conv_I4));

                    // For enums we also pass the enum's string name via constrained virtual ToString()
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldarg_0));
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldflda, field));
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Constrained, fieldType));
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(object), "ToString")));
                }
                else if (fieldType.IsValueType && !IsKnownTypedEventField(fieldType))
                {
                    // Box custom value types before passing to EventData<PartModule, string, object>.Fire
                    _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Box, fieldType));
                }

                CallFunctionByFieldType(fieldType);
            }

            FixFallbackInstructions(startComparisonInstructions, jmpInstructions);
        }

        private static bool IsKnownTypedEventField(Type fieldType)
        {
            return fieldType == typeof(bool)
                   || fieldType == typeof(short)
                   || fieldType == typeof(ushort)
                   || fieldType == typeof(int)
                   || fieldType == typeof(uint)
                   || fieldType == typeof(float)
                   || fieldType == typeof(long)
                   || fieldType == typeof(ulong)
                   || fieldType == typeof(double)
                   || fieldType == typeof(string)
                   || fieldType == typeof(Quaternion)
                   || fieldType == typeof(Vector2)
                   || fieldType == typeof(Vector3)
                   || fieldType.IsEnum;
        }

        private static CodeInstruction CreateStloc(LocalBuilder localVar)
        {
            switch (localVar.LocalIndex)
            {
                case 0: return new CodeInstruction(OpCodes.Stloc_0);
                case 1: return new CodeInstruction(OpCodes.Stloc_1);
                case 2: return new CodeInstruction(OpCodes.Stloc_2);
                case 3: return new CodeInstruction(OpCodes.Stloc_3);
                default: return new CodeInstruction(OpCodes.Stloc, localVar);
            }
        }

        private static CodeInstruction CreateLdloc(LocalBuilder localVar)
        {
            switch (localVar.LocalIndex)
            {
                case 0: return new CodeInstruction(OpCodes.Ldloc_0);
                case 1: return new CodeInstruction(OpCodes.Ldloc_1);
                case 2: return new CodeInstruction(OpCodes.Ldloc_2);
                case 3: return new CodeInstruction(OpCodes.Ldloc_3);
                default: return new CodeInstruction(OpCodes.Ldloc, localVar);
            }
        }

        private void FixFallbackInstructions(List<CodeInstruction> startComparisonInstructions, List<CodeInstruction> jmpInstructions)
        {
            for (var i = 0; i < startComparisonInstructions.Count; i++)
            {
                var lbl = _generator.DefineLabel();
                startComparisonInstructions[i].labels.Add(lbl);
                jmpInstructions[i].operand = lbl;
            }
        }

        private void RedirectExistingReturns(List<CodeInstruction> codes, CodeInstruction firstCheckInstruction)
        {
            var firstCheck = _generator.DefineLabel();
            firstCheckInstruction.labels.Add(firstCheck);

            var lastReturnInstructionLabels = codes.Last().labels;

            // Skip the last "ret" of the function and the newly inserted firstCheckInstruction.
            for (var i = 0; i < codes.Count - 2; i++)
            {
                if (codes[i].opcode == OpCodes.Ret)
                {
                    codes[i].opcode = OpCodes.Br;
                    codes[i].operand = firstCheck;
                }
                else if (codes[i].operand is Label lbl && lastReturnInstructionLabels.Contains(lbl))
                {
                    codes[i].opcode = PromoteShortBranch(codes[i].opcode);
                    codes[i].operand = firstCheck;
                }
            }
        }

        private static OpCode PromoteShortBranch(OpCode opcode)
        {
            if (opcode == OpCodes.Br_S) return OpCodes.Br;
            if (opcode == OpCodes.Brfalse_S) return OpCodes.Brfalse;
            if (opcode == OpCodes.Brtrue_S) return OpCodes.Brtrue;
            if (opcode == OpCodes.Leave_S) return OpCodes.Leave;
            if (opcode == OpCodes.Beq_S) return OpCodes.Beq;
            if (opcode == OpCodes.Bne_Un_S) return OpCodes.Bne_Un;
            if (opcode == OpCodes.Bge_S) return OpCodes.Bge;
            if (opcode == OpCodes.Bge_Un_S) return OpCodes.Bge_Un;
            if (opcode == OpCodes.Bgt_S) return OpCodes.Bgt;
            if (opcode == OpCodes.Bgt_Un_S) return OpCodes.Bgt_Un;
            if (opcode == OpCodes.Ble_S) return OpCodes.Ble;
            if (opcode == OpCodes.Ble_Un_S) return OpCodes.Ble_Un;
            if (opcode == OpCodes.Blt_S) return OpCodes.Blt;
            if (opcode == OpCodes.Blt_Un_S) return OpCodes.Blt_Un;
            return opcode;
        }

        /// <summary>
        /// Calls the correct onPartModuleXXXFieldChanged based on type
        /// </summary>
        private void LoadFunctionByFieldType(Type fieldType)
        {
            if (fieldType == typeof(bool))
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldsfld, AccessTools.Field(typeof(PartModuleEvent), "onPartModuleBoolFieldChanged")));
            }
            else if (fieldType == typeof(short))
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldsfld, AccessTools.Field(typeof(PartModuleEvent), "onPartModuleShortFieldChanged")));
            }
            else if (fieldType == typeof(ushort))
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldsfld, AccessTools.Field(typeof(PartModuleEvent), "onPartModuleUShortFieldChanged")));
            }
            else if (fieldType == typeof(int))
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldsfld, AccessTools.Field(typeof(PartModuleEvent), "onPartModuleIntFieldChanged")));
            }
            else if (fieldType == typeof(uint))
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldsfld, AccessTools.Field(typeof(PartModuleEvent), "onPartModuleUIntFieldChanged")));
            }
            else if (fieldType == typeof(float))
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldsfld, AccessTools.Field(typeof(PartModuleEvent), "onPartModuleFloatFieldChanged")));
            }
            else if (fieldType == typeof(long))
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldsfld, AccessTools.Field(typeof(PartModuleEvent), "onPartModuleLongFieldChanged")));
            }
            else if (fieldType == typeof(ulong))
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldsfld, AccessTools.Field(typeof(PartModuleEvent), "onPartModuleULongFieldChanged")));
            }
            else if (fieldType == typeof(double))
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldsfld, AccessTools.Field(typeof(PartModuleEvent), "onPartModuleDoubleFieldChanged")));
            }
            else if (fieldType == typeof(string))
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldsfld, AccessTools.Field(typeof(PartModuleEvent), "onPartModuleStringFieldChanged")));
            }
            else if (fieldType == typeof(Quaternion))
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldsfld, AccessTools.Field(typeof(PartModuleEvent), "onPartModuleQuaternionFieldChanged")));
            }
            else if (fieldType == typeof(Vector2))
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldsfld, AccessTools.Field(typeof(PartModuleEvent), "onPartModuleVector2FieldChanged")));
            }
            else if (fieldType == typeof(Vector3))
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldsfld, AccessTools.Field(typeof(PartModuleEvent), "onPartModuleVector3FieldChanged")));
            }
            else if (fieldType.IsEnum)
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldsfld, AccessTools.Field(typeof(PartModuleEvent), "onPartModuleEnumFieldChanged")));
            }
            else
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Ldsfld, AccessTools.Field(typeof(PartModuleEvent), "onPartModuleObjectFieldChanged")));
            }
        }

        /// <summary>
        /// Calls the correct Fire() based on type
        /// </summary>
        private void CallFunctionByFieldType(Type fieldType)
        {
            if (fieldType == typeof(bool))
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(EventData<PartModule, string, bool>), "Fire")));
            }
            else if (fieldType == typeof(short))
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(EventData<PartModule, string, short>), "Fire")));
            }
            else if (fieldType == typeof(ushort))
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(EventData<PartModule, string, ushort>), "Fire")));
            }
            else if (fieldType == typeof(int))
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(EventData<PartModule, string, int>), "Fire")));
            }
            else if (fieldType == typeof(uint))
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(EventData<PartModule, string, uint>), "Fire")));
            }
            else if (fieldType == typeof(float))
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(EventData<PartModule, string, float>), "Fire")));
            }
            else if (fieldType == typeof(long))
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(EventData<PartModule, string, long>), "Fire")));
            }
            else if (fieldType == typeof(ulong))
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(EventData<PartModule, string, ulong>), "Fire")));
            }
            else if (fieldType == typeof(double))
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(EventData<PartModule, string, double>), "Fire")));
            }
            else if (fieldType == typeof(string))
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(EventData<PartModule, string, string>), "Fire")));
            }
            else if (fieldType == typeof(Quaternion))
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(EventData<PartModule, string, Quaternion>), "Fire")));
            }
            else if (fieldType == typeof(Vector2))
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(EventData<PartModule, string, Vector2>), "Fire")));
            }
            else if (fieldType == typeof(Vector3))
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(EventData<PartModule, string, Vector3>), "Fire")));
            }
            else if (fieldType.IsEnum)
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(EventData<PartModule, string, int, string>), "Fire")));
            }
            else
            {
                _codes.Insert(LastIndex, new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(EventData<PartModule, string, object>), "Fire")));
            }
        }
    }
}
