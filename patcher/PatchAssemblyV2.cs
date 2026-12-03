using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

class PatchAssemblyV2
{
    static int Main(string[] args)
    {
        if (args.Length < 3)
        {
            Console.WriteLine("Usage: PatchAssemblyV2.exe <inputAssembly> <mutouPortDll> <outputAssembly>");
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

            var mOnItemManagerAwake = mod.ImportReference(portType.Methods.First(m => m.Name == "OnItemManagerAwake"));
            var mOnAchievementManagerAwake = mod.ImportReference(portType.Methods.First(m => m.Name == "OnAchievementManagerAwake"));
            var mOnShopStartPre = mod.ImportReference(portType.Methods.First(m => m.Name == "OnShopStartPre"));
            var mOnShopShowPost = mod.ImportReference(portType.Methods.First(m => m.Name == "OnShopShowPost"));
            var mOnShopEquipItem = mod.ImportReference(portType.Methods.First(m => m.Name == "OnShopEquipItem"));
            var mCleanupUselessUI = mod.ImportReference(portType.Methods.First(m => m.Name == "CleanupUselessUI"));

            // 1. ItemManager.Awake -> call OnItemManagerAwake(this) before Ret
            {
                var t = mod.GetType("ItemManager");
                var m = t.Methods.First(x => x.Name == "Awake");
                InsertBeforeAllRets(m, il => new[] { il.Create(OpCodes.Ldarg_0), il.Create(OpCodes.Call, mOnItemManagerAwake) });
                Console.WriteLine("Patched ItemManager.Awake");
            }

            // 2. AchievementManager.Awake -> call OnAchievementManagerAwake(this) before Ret
            {
                var t = mod.GetType("AchievementManager");
                var m = t.Methods.First(x => x.Name == "Awake");
                InsertBeforeAllRets(m, il => new[] { il.Create(OpCodes.Ldarg_0), il.Create(OpCodes.Call, mOnAchievementManagerAwake) });
                Console.WriteLine("Patched AchievementManager.Awake");
            }

            // 3. GUIShop.Start -> call OnShopStartPre(this) at start
            {
                var t = mod.GetType("GUIShop");
                var m = t.Methods.First(x => x.Name == "Start");
                var il = m.Body.GetILProcessor();
                var first = m.Body.Instructions[0];
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
                il.InsertBefore(first, il.Create(OpCodes.Call, mOnShopStartPre));
                Console.WriteLine("Patched GUIShop.Start");
            }

            // 4. GUIShop.Show -> call OnShopShowPost(this) before Ret
            {
                var t = mod.GetType("GUIShop");
                var m = t.Methods.First(x => x.Name == "Show");
                InsertBeforeAllRets(m, il => new[] { il.Create(OpCodes.Ldarg_0), il.Create(OpCodes.Call, mOnShopShowPost) });
                Console.WriteLine("Patched GUIShop.Show");
            }

            // 5. GUIShop.EquipItem -> replace with OnShopEquipItem(this)
            {
                var t = mod.GetType("GUIShop");
                var m = t.Methods.First(x => x.Name == "EquipItem");
                m.Body.Instructions.Clear();
                m.Body.Variables.Clear();
                m.Body.ExceptionHandlers.Clear();
                var il = m.Body.GetILProcessor();
                il.Append(il.Create(OpCodes.Ldarg_0));
                il.Append(il.Create(OpCodes.Call, mOnShopEquipItem));
                il.Append(il.Create(OpCodes.Ret));
                Console.WriteLine("Patched GUIShop.EquipItem");
            }

            // 6. Disable day7reward, zaixianjl, duihuanma completely
            MakeNoOp(mod, "day7reward", "initButton");
            MakeNoOp(mod, "day7reward", "init");
            MakeNoOp(mod, "zaixianjl", "init");
            MakeNoOp(mod, "zaixianjl", "show");
            MakeNoOp(mod, "zaixianjl", "click");
            MakeNoOp(mod, "duihuanma", "init");
            MakeNoOp(mod, "duihuanma", "setShow");

            // 7. Disable all promo popups, ad rewards, and useless channel callbacks in SkiGameManager
            string[] noOpGmMethods = new string[]
            {
                "showpushes", "showslopepushes", "showsuitpushes", "showcoinpushes",
                "ShowNewYearPushhod", "showSki2Pushhod", "showYYBPushhod",
                "ShowAdReward", "initKuang",
                "ClickMoreGame", "ClickCommunity", "ClickShareGame",
                "ClickScore", "ClickThankYouButton", "ClickIdianPing", "GetGift"
            };
            foreach (string mn in noOpGmMethods)
            {
                MakeNoOp(mod, "SkiGameManager", mn);
            }

            // 8. SkiGameManager.Start -> call CleanupUselessUI(this) before Ret
            {
                var t = mod.GetType("SkiGameManager");
                var m = t.Methods.First(x => x.Name == "Start");
                InsertBeforeAllRets(m, il => new[] { il.Create(OpCodes.Ldarg_0), il.Create(OpCodes.Call, mCleanupUselessUI) });
                Console.WriteLine("Patched SkiGameManager.Start");
            }

            asm.Write(outputDll);
            Console.WriteLine("Successfully wrote v2 patched assembly to " + outputDll);
        }
        return 0;
    }

    static void MakeNoOp(ModuleDefinition mod, string typeName, string methodName)
    {
        var t = mod.GetType(typeName);
        if (t == null) { Console.WriteLine("WARN: Type not found " + typeName); return; }
        var m = t.Methods.FirstOrDefault(x => x.Name == methodName);
        if (m == null) { Console.WriteLine("WARN: Method not found " + typeName + "." + methodName); return; }
        m.Body.Instructions.Clear();
        m.Body.Variables.Clear();
        m.Body.ExceptionHandlers.Clear();
        var il = m.Body.GetILProcessor();
        if (m.ReturnType.FullName != "System.Void")
        {
            if (m.ReturnType.FullName == "System.Boolean" || m.ReturnType.FullName == "System.Int32")
                il.Append(il.Create(OpCodes.Ldc_I4_0));
            else
                il.Append(il.Create(OpCodes.Ldnull));
        }
        il.Append(il.Create(OpCodes.Ret));
        Console.WriteLine("No-op'd " + typeName + "." + methodName);
    }

    static void InsertBeforeAllRets(MethodDefinition m, Func<ILProcessor, Instruction[]> buildIns)
    {
        var il = m.Body.GetILProcessor();
        var rets = m.Body.Instructions.Where(x => x.OpCode == OpCodes.Ret).ToList();
        foreach (var ret in rets)
        {
            var newIns = buildIns(il);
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
