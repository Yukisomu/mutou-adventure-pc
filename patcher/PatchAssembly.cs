using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

class PatchAssembly
{
    static int Main(string[] args)
    {
        if (args.Length < 3)
        {
            Console.WriteLine("Usage: PatchAssembly.exe <inputAssembly> <mutouPortDll> <outputAssembly>");
            return 1;
        }
        string inputDll = args[0];
        string portDll = args[1];
        string outputDll = args[2];
        string mgdDir = Path.GetDirectoryName(portDll);

        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(mgdDir);
        resolver.AddSearchDirectory(Path.GetDirectoryName(inputDll));

        var readParams = new ReaderParameters { AssemblyResolver = resolver, ReadSymbols = false };
        using (var asm = AssemblyDefinition.ReadAssembly(inputDll, readParams))
        using (var portAsm = AssemblyDefinition.ReadAssembly(portDll, readParams))
        {
            var mod = asm.MainModule;
            var portType = portAsm.MainModule.GetType("MutouPCPort.PCPortRuntime");

            var mIsItemUnlocked = mod.ImportReference(portType.Methods.First(m => m.Name == "IsItemUnlocked"));
            var mOnItemRefreshCost = mod.ImportReference(portType.Methods.First(m => m.Name == "OnItemRefreshCost"));
            var mOnAfterSetTheme = mod.ImportReference(portType.Methods.First(m => m.Name == "OnAfterSetTheme"));
            var mOnSlopeEnabled = mod.ImportReference(portType.Methods.First(m => m.Name == "OnSlopeEnabled"));
            var mResolveStartingSkier = mod.ImportReference(portType.Methods.First(m => m.Name == "ResolveStartingSkierPrefab"));

            // [Fix 1a] Item.get_Unlocked, Item_Product.get_Unlocked, Item_Product_Slope.get_Unlocked
            foreach (string typeName in new[] { "Item", "Item_Product", "Item_Product_Slope" })
            {
                var t = mod.GetType(typeName);
                var m = t.Methods.First(x => x.Name == "get_Unlocked");
                ReplaceWithCallThis(m, mIsItemUnlocked);
                Console.WriteLine("Patched " + typeName + ".get_Unlocked");
            }

            // [Fix 1b] Item.RefreshCurrentCost -> zero out cost & requiredLevel before setting m_currentCost
            {
                var t = mod.GetType("Item");
                var m = t.Methods.First(x => x.Name == "RefreshCurrentCost");
                var il = m.Body.GetILProcessor();
                var first = m.Body.Instructions[0];
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
                il.InsertBefore(first, il.Create(OpCodes.Call, mOnItemRefreshCost));
                Console.WriteLine("Patched Item.RefreshCurrentCost");
            }

            // [Fix 1c] ItemSet.SelectDependentItems -> no-op so unlocking/switching maps doesn't overwrite skin/snowmobile
            {
                var t = mod.GetType("ItemSet");
                var m = t.Methods.First(x => x.Name == "SelectDependentItems");
                m.Body.Instructions.Clear();
                m.Body.Variables.Clear();
                m.Body.ExceptionHandlers.Clear();
                var il = m.Body.GetILProcessor();
                il.Append(il.Create(OpCodes.Ret));
                Console.WriteLine("Patched ItemSet.SelectDependentItems -> no-op");
            }

            // [Fix 2a] MaterialManager.SetTheme -> call OnAfterSetTheme() before every Ret
            {
                var t = mod.GetType("MaterialManager");
                var m = t.Methods.First(x => x.Name == "SetTheme");
                InsertBeforeAllRets(m, il => new[] { il.Create(OpCodes.Call, mOnAfterSetTheme) });
                Console.WriteLine("Patched MaterialManager.SetTheme");
            }

            // [Fix 2b] SkiGameManager.heibaiwolf_init -> replace "npc_wolf_spooky" with "npc_wolf"
            {
                var t = mod.GetType("SkiGameManager");
                var m = t.Methods.First(x => x.Name == "heibaiwolf_init");
                int replaced = 0;
                foreach (var ins in m.Body.Instructions)
                {
                    if (ins.OpCode == OpCodes.Ldstr && (ins.Operand as string) == "npc_wolf_spooky")
                    {
                        ins.Operand = "npc_wolf";
                        replaced++;
                    }
                }
                Console.WriteLine("Patched SkiGameManager.heibaiwolf_init (replaced " + replaced + " spooky refs)");
            }

            // [Fix 2c] Slope / Slope_360 / Slope_PandaPass OnEnable -> call OnSlopeEnabled(this) before Ret
            foreach (string slopeType in new[] { "Slope", "Slope_360", "Slope_PandaPass" })
            {
                var t = mod.GetType(slopeType);
                if (t == null) continue;
                var m = t.Methods.FirstOrDefault(x => x.Name == "OnEnable");
                if (m != null)
                {
                    InsertBeforeAllRets(m, il => new[] { il.Create(OpCodes.Ldarg_0), il.Create(OpCodes.Call, mOnSlopeEnabled) });
                    Console.WriteLine("Patched " + slopeType + ".OnEnable");
                }
            }

            // [Fix 2d] Slope.GetStartingSkier -> always return StartingSkier.Instance (skip map overrides)
            {
                var t = mod.GetType("Slope");
                var m = t.Methods.First(x => x.Name == "GetStartingSkier");
                var stType = mod.GetType("StartingSkier");
                var fInst = stType.Fields.First(f => f.Name == "Instance");
                m.Body.Instructions.Clear();
                m.Body.Variables.Clear();
                m.Body.ExceptionHandlers.Clear();
                var il = m.Body.GetILProcessor();
                il.Append(il.Create(OpCodes.Ldsfld, fInst));
                il.Append(il.Create(OpCodes.Ret));
                Console.WriteLine("Patched Slope.GetStartingSkier");
            }

            // [Fix 3] SkiGameManager.SpawnPlayer -> wrap startingSkier.skier with ResolveStartingSkierPrefab
            {
                var t = mod.GetType("SkiGameManager");
                var m = t.Methods.First(x => x.Name == "SpawnPlayer");
                var il = m.Body.GetILProcessor();
                int patched = 0;
                for (int i = 0; i < m.Body.Instructions.Count; i++)
                {
                    var ins = m.Body.Instructions[i];
                    FieldReference fr = ins.Operand as FieldReference;
                    if (ins.OpCode == OpCodes.Ldfld && fr != null && fr.Name == "skier" && fr.DeclaringType.Name == "StartingSkier")
                    {
                        il.InsertAfter(ins, il.Create(OpCodes.Call, mResolveStartingSkier));
                        patched++;
                        break;
                    }
                }
                if (patched == 0) throw new Exception("Failed to find StartingSkier.skier ldfld in SkiGameManager.SpawnPlayer!");
                Console.WriteLine("Patched SkiGameManager.SpawnPlayer (ResolveStartingSkierPrefab)");
            }

            asm.Write(outputDll);
            Console.WriteLine("Successfully wrote patched assembly to " + outputDll);
        }
        return 0;
    }

    static void ReplaceWithCallThis(MethodDefinition m, MethodReference target)
    {
        m.Body.Instructions.Clear();
        m.Body.Variables.Clear();
        m.Body.ExceptionHandlers.Clear();
        var il = m.Body.GetILProcessor();
        il.Append(il.Create(OpCodes.Ldarg_0));
        il.Append(il.Create(OpCodes.Call, target));
        il.Append(il.Create(OpCodes.Ret));
    }

    static void InsertBeforeAllRets(MethodDefinition m, Func<ILProcessor, Instruction[]> buildIns)
    {
        var il = m.Body.GetILProcessor();
        var rets = m.Body.Instructions.Where(x => x.OpCode == OpCodes.Ret).ToList();
        foreach (var ret in rets)
        {
            var newIns = buildIns(il);
            // Redirect any branches targeting ret to the first inserted instruction
            foreach (var ins in m.Body.Instructions)
            {
                Instruction[] arr = ins.Operand as Instruction[];
                if (ins.Operand == ret)
                {
                    ins.Operand = newIns[0];
                }
                else if (arr != null)
                {
                    for (int k = 0; k < arr.Length; k++)
                        if (arr[k] == ret) arr[k] = newIns[0];
                }
            }
            foreach (var ni in newIns)
            {
                il.InsertBefore(ret, ni);
            }
        }
    }
}
