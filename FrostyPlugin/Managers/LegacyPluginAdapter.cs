using Mono.Cecil;
using Mono.Cecil.Cil;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Frosty.Core.Managers
{
    // [SWBF2 fix] plugins built for Frosty 1.0.6.x name types that have since moved and call methods that have
    // since gained optional parameters; this points those references at the current code, in memory only
    internal sealed class LegacyPluginAdapter : IDisposable
    {
        private static readonly string[] s_frostyAssemblies = { "FrostySdk", "FrostyCore", "FrostyControls", "FrostyHash", "FrostyModSupport" };

        private readonly DefaultAssemblyResolver m_resolver = new DefaultAssemblyResolver();

        public LegacyPluginAdapter(string frostyDirectory)
        {
            m_resolver.AddSearchDirectory(frostyDirectory);
        }

        public void Dispose()
        {
            m_resolver.Dispose();
        }

        // returns the adapted assembly, or null when the plugin needs no changes
        public byte[] Adapt(string pluginPath, List<string> changes)
        {
            using (ModuleDefinition module = ModuleDefinition.ReadModule(pluginPath, new ReaderParameters { AssemblyResolver = m_resolver, InMemory = true }))
            {
                // writing a mixed-mode assembly back out would drop its native code
                if ((module.Attributes & ModuleAttributes.ILOnly) == 0 || !module.AssemblyReferences.Any(r => s_frostyAssemblies.Contains(r.Name)))
                    return null;

                RetargetMovedTypes(module, changes);

                Dictionary<MethodReference, MethodReference> replacements = FindWidenedMethods(module, changes);
                if (replacements.Count > 0)
                {
                    FixAttributes(module, replacements);
                    foreach (TypeDefinition type in module.GetTypes())
                    {
                        foreach (MethodDefinition method in type.Methods)
                        {
                            if (method.HasBody)
                                FixCalls(method.Body, replacements);
                        }
                    }
                }

                if (changes.Count == 0)
                    return null;

                using (MemoryStream ms = new MemoryStream())
                {
                    module.Write(ms);
                    return ms.ToArray();
                }
            }
        }

        private static bool IsFrosty(IMetadataScope scope)
        {
            return scope is AssemblyNameReference reference && s_frostyAssemblies.Contains(reference.Name);
        }

        private static TypeDefinition TryResolve(TypeReference type)
        {
            try
            {
                return type?.Resolve();
            }
            catch (AssemblyResolutionException)
            {
                return null;
            }
        }

        private void RetargetMovedTypes(ModuleDefinition module, List<string> changes)
        {
            foreach (TypeReference type in module.GetTypeReferences())
            {
                if (type.IsNested || !IsFrosty(type.Scope))
                    continue;

                ModuleDefinition target;
                try
                {
                    target = m_resolver.Resolve((AssemblyNameReference)type.Scope).MainModule;
                }
                catch (AssemblyResolutionException)
                {
                    continue;
                }

                if (target.GetType(type.Namespace, type.Name) != null)
                    continue;

                List<TypeDefinition> matches = target.Types.Where(t => t.IsPublic && t.Name == type.Name).ToList();
                if (matches.Count != 1)
                    continue;

                changes.Add($"{type.FullName} is now {matches[0].FullName}");
                type.Namespace = matches[0].Namespace;
            }
        }

        // unresolved method references that match a current method once its trailing optional parameters are left off
        private static Dictionary<MethodReference, MethodReference> FindWidenedMethods(ModuleDefinition module, List<string> changes)
        {
            Dictionary<MethodReference, MethodReference> replacements = new Dictionary<MethodReference, MethodReference>();
            foreach (MemberReference member in module.GetMemberReferences())
            {
                if (!(member is MethodReference method) || method.HasGenericParameters || method.DeclaringType.IsGenericInstance || !IsFrosty(method.DeclaringType.Scope))
                    continue;

                TypeDefinition type;
                try
                {
                    if (method.Resolve() != null)
                        continue;
                    type = method.DeclaringType.Resolve();
                }
                catch (AssemblyResolutionException)
                {
                    continue;
                }

                MethodDefinition match = null;
                int matchCount = 0;
                for (; type != null && matchCount == 0; type = TryResolve(type.BaseType))
                {
                    foreach (MethodDefinition candidate in type.Methods)
                    {
                        if (IsWidened(method, candidate))
                        {
                            match = candidate;
                            matchCount++;
                        }
                    }
                }

                if (matchCount != 1)
                    continue;

                MethodReference replacement = new MethodReference(method.Name, method.ReturnType, method.DeclaringType)
                {
                    HasThis = method.HasThis,
                    ExplicitThis = method.ExplicitThis,
                    CallingConvention = method.CallingConvention
                };
                foreach (ParameterDefinition parameter in method.Parameters)
                    replacement.Parameters.Add(new ParameterDefinition(parameter.ParameterType));
                for (int i = method.Parameters.Count; i < match.Parameters.Count; i++)
                {
                    ParameterDefinition extra = match.Parameters[i];
                    replacement.Parameters.Add(new ParameterDefinition(extra.Name, extra.Attributes, module.ImportReference(extra.ParameterType)) { Constant = extra.Constant });
                }

                replacements.Add(method, replacement);
                changes.Add($"{method.DeclaringType.Name}.{method.Name} has {match.Parameters.Count - method.Parameters.Count} new optional parameter(s)");
            }
            return replacements;
        }

        private static bool IsWidened(MethodReference reference, MethodDefinition candidate)
        {
            if (candidate.Name != reference.Name || candidate.HasThis != reference.HasThis || candidate.HasGenericParameters
                || candidate.Parameters.Count <= reference.Parameters.Count
                || candidate.ReturnType.FullName != reference.ReturnType.FullName)
                return false;

            for (int i = 0; i < candidate.Parameters.Count; i++)
            {
                ParameterDefinition parameter = candidate.Parameters[i];
                if (i < reference.Parameters.Count)
                {
                    if (parameter.ParameterType.FullName != reference.Parameters[i].ParameterType.FullName)
                        return false;
                }
                else if (!parameter.IsOptional || !parameter.HasConstant || (parameter.Constant == null && parameter.ParameterType.IsValueType))
                {
                    return false;
                }
            }
            return true;
        }

        private static void FixAttributes(ModuleDefinition module, Dictionary<MethodReference, MethodReference> replacements)
        {
            List<ICustomAttributeProvider> providers = new List<ICustomAttributeProvider> { module.Assembly, module };
            foreach (TypeDefinition type in module.GetTypes())
            {
                providers.Add(type);
                providers.AddRange(type.Methods);
                providers.AddRange(type.Fields);
                providers.AddRange(type.Properties);
                providers.AddRange(type.Events);
            }

            foreach (ICustomAttributeProvider provider in providers)
            {
                if (!provider.HasCustomAttributes)
                    continue;

                for (int i = 0; i < provider.CustomAttributes.Count; i++)
                {
                    CustomAttribute old = provider.CustomAttributes[i];
                    if (!replacements.TryGetValue(old.Constructor, out MethodReference replacement))
                        continue;

                    CustomAttribute attribute = new CustomAttribute(replacement);
                    foreach (CustomAttributeArgument argument in old.ConstructorArguments)
                        attribute.ConstructorArguments.Add(argument);
                    for (int p = old.ConstructorArguments.Count; p < replacement.Parameters.Count; p++)
                        attribute.ConstructorArguments.Add(new CustomAttributeArgument(replacement.Parameters[p].ParameterType, replacement.Parameters[p].Constant));
                    foreach (CustomAttributeNamedArgument argument in old.Fields)
                        attribute.Fields.Add(argument);
                    foreach (CustomAttributeNamedArgument argument in old.Properties)
                        attribute.Properties.Add(argument);

                    provider.CustomAttributes[i] = attribute;
                }
            }
        }

        private static void FixCalls(MethodBody body, Dictionary<MethodReference, MethodReference> replacements)
        {
            bool changed = false;
            for (int i = 0; i < body.Instructions.Count; i++)
            {
                Instruction instruction = body.Instructions[i];
                if (!(instruction.Operand is MethodReference called) || !replacements.TryGetValue(called, out MethodReference replacement))
                    continue;

                // the call turns into the first default value, so jumps to it still land ahead of the new arguments
                List<Instruction> added = new List<Instruction>();
                for (int p = called.Parameters.Count; p < replacement.Parameters.Count; p++)
                    added.Add(LoadConstant(replacement.Parameters[p].Constant));
                added.Add(Instruction.Create(instruction.OpCode, replacement));

                instruction.OpCode = added[0].OpCode;
                instruction.Operand = added[0].Operand;
                for (int a = 1; a < added.Count; a++)
                    body.Instructions.Insert(i + a, added[a]);

                i += added.Count - 1;
                changed = true;
            }

            if (!changed)
                return;

            // the method grew, so short jumps may no longer reach
            foreach (Instruction instruction in body.Instructions)
            {
                if (instruction.OpCode.OperandType == OperandType.ShortInlineBrTarget)
                    instruction.OpCode = LongForm(instruction.OpCode);
            }
        }

        private static Instruction LoadConstant(object value)
        {
            switch (value)
            {
                case null: return Instruction.Create(OpCodes.Ldnull);
                case string s: return Instruction.Create(OpCodes.Ldstr, s);
                case bool b: return Instruction.Create(OpCodes.Ldc_I4, b ? 1 : 0);
                case long l: return Instruction.Create(OpCodes.Ldc_I8, l);
                case ulong ul: return Instruction.Create(OpCodes.Ldc_I8, unchecked((long)ul));
                case float f: return Instruction.Create(OpCodes.Ldc_R4, f);
                case double d: return Instruction.Create(OpCodes.Ldc_R8, d);
                case uint ui: return Instruction.Create(OpCodes.Ldc_I4, unchecked((int)ui));
                case char c: return Instruction.Create(OpCodes.Ldc_I4, (int)c);
                default: return Instruction.Create(OpCodes.Ldc_I4, Convert.ToInt32(value));
            }
        }

        private static OpCode LongForm(OpCode opCode)
        {
            switch (opCode.Code)
            {
                case Code.Br_S: return OpCodes.Br;
                case Code.Brfalse_S: return OpCodes.Brfalse;
                case Code.Brtrue_S: return OpCodes.Brtrue;
                case Code.Beq_S: return OpCodes.Beq;
                case Code.Bge_S: return OpCodes.Bge;
                case Code.Bgt_S: return OpCodes.Bgt;
                case Code.Ble_S: return OpCodes.Ble;
                case Code.Blt_S: return OpCodes.Blt;
                case Code.Bne_Un_S: return OpCodes.Bne_Un;
                case Code.Bge_Un_S: return OpCodes.Bge_Un;
                case Code.Bgt_Un_S: return OpCodes.Bgt_Un;
                case Code.Ble_Un_S: return OpCodes.Ble_Un;
                case Code.Blt_Un_S: return OpCodes.Blt_Un;
                case Code.Leave_S: return OpCodes.Leave;
                default: return opCode;
            }
        }
    }
}
