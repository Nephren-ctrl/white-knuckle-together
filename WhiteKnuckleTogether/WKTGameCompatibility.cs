using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Mono.Cecil;

namespace WhiteKnuckleTogether {
    /// <summary>
    /// Finds what the mod uses from the game that the installed game no longer has. A game update can rename or remove a
    /// member while every patch still applies; the mod then only fails once that code runs, singleplayer included.
    /// </summary>
    internal static class WKTGameCompatibility {
        private const byte c_nullable_flag = 2;

        public static void FindMissing(Assembly mod, IEnumerable<string> searchDirectories, List<string> missing) {
            FindUnresolvedReferences(mod.Location, searchDirectories, missing);
            FindFailedLookups(mod, missing);
        }

        public static void FindUnresolvedReferences(string modPath, IEnumerable<string> searchDirectories, List<string> missing) {
            using var resolver = new DefaultAssemblyResolver();
            // The defaults include the working directory, which is the game folder: it can hold a stray Assembly-CSharp.dll.
            foreach (var directory in resolver.GetSearchDirectories())
                resolver.RemoveSearchDirectory(directory);
            foreach (var directory in searchDirectories)
                resolver.AddSearchDirectory(directory);
            resolver.AddSearchDirectory(Path.GetDirectoryName(modPath));
            using var module = ModuleDefinition.ReadModule(modPath, new ReaderParameters { AssemblyResolver = resolver });
            foreach (var type in module.GetTypeReferences())
                if (TryResolve(type) == null)
                    missing.Add(type.FullName);
            foreach (var member in module.GetMemberReferences()) {
                // Multidimensional array methods are made by the runtime and have no definition to find.
                if (member.DeclaringType is ArrayType) continue;
                if (TryResolve(member) == null)
                    missing.Add(member.FullName);
            }
        }

        private static IMemberDefinition? TryResolve(MemberReference reference) {
            try {
                return reference.Resolve();
            }
            catch (AssemblyResolutionException) {
                return null;
            }
        }

        // Members looked up by name run in static initializers: a missing one throws there or is left null.
        private static void FindFailedLookups(Assembly mod, List<string> missing) {
            foreach (var type in AccessTools.GetTypesFromAssembly(mod)) {
                if (type.ContainsGenericParameters) continue;
                try {
                    RuntimeHelpers.RunClassConstructor(type.TypeHandle);
                }
                catch (TypeInitializationException e) {
                    missing.Add($"{type.FullName}: {e.InnerException?.Message}");
                    continue;
                }
                foreach (var field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)) {
                    if (!field.IsInitOnly || field.FieldType.IsValueType) continue;
                    if (!typeof(MemberInfo).IsAssignableFrom(field.FieldType) && !typeof(Delegate).IsAssignableFrom(field.FieldType)) continue;
                    if (field.GetValue(null) == null && !IsDeclaredNullable(field))
                        missing.Add($"{type.FullName}.{field.Name}");
                }
            }
        }

        private static bool IsDeclaredNullable(FieldInfo field) {
            var flag = NullableFlag(field.CustomAttributes, "System.Runtime.CompilerServices.NullableAttribute");
            for (var type = field.DeclaringType; flag == null && type != null; type = type.DeclaringType)
                flag = NullableFlag(type.CustomAttributes, "System.Runtime.CompilerServices.NullableContextAttribute");
            return flag == c_nullable_flag;
        }

        private static byte? NullableFlag(IEnumerable<CustomAttributeData> attributes, string attributeName) {
            var attribute = attributes.FirstOrDefault(a => a.AttributeType.FullName == attributeName);
            if (attribute == null) return null;
            return attribute.ConstructorArguments[0].Value switch {
                byte flag => flag,
                IReadOnlyCollection<CustomAttributeTypedArgument> flags => (byte)flags.First().Value,
                _ => null
            };
        }
    }
}
