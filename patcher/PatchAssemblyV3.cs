using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

class PatchAssemblyV3
{
    static int Main(string[] args)
    {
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
            var mOnUpdateDetails = mod.ImportReference(portType.Methods.First(x => x.Name == "OnShopUpdateItemDetailsPost"));

            // Hook GUIShop.UpdateItemDetails -> call OnShopUpdateItemDetailsPost(this) before Ret
            var t = mod.GetType("GUIShop");
            var m = t.Methods.First(x => x.Name == "UpdateItemDetails");
            // Check if already hooked
            bool already = m.Body.Instructions.Any(ins => (ins.Operand as MethodReference) != null && ((MethodReference)ins.Operand).Name == "OnShopUpdateItemDetailsPost");
            if (!already)
            {
                var il = m.Body.GetILProcessor();
                var rets = m.Body.Instructions.Where(x => x.OpCode == OpCodes.Ret).ToList();
                foreach (var ret in rets)
                {
                    var i0 = il.Create(OpCodes.Ldarg_0);
                    var i1 = il.Create(OpCodes.Call, mOnUpdateDetails);
                    foreach (var ins in m.Body.Instructions)
                    {
                        Instruction[] arr = ins.Operand as Instruction[];
                        if (ins.Operand == ret) ins.Operand = i0;
                        else if (arr != null)
                        {
                            for (int k = 0; k < arr.Length; k++)
                                if (arr[k] == ret) arr[k] = i0;
                        }
                    }
                    il.InsertBefore(ret, i0);
                    il.InsertBefore(ret, i1);
                }
                Console.WriteLine("Patched GUIShop.UpdateItemDetails");
            }

            asm.Write(outputDll);
            Console.WriteLine("Wrote V3 patched assembly OK");
        }
        return 0;
    }
}
