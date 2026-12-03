using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

class PatchAssemblyV4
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
            var mOnLoadPost = mod.ImportReference(portType.Methods.First(x => x.Name == "OnItemManagerLoadPost"));

            // Hook ItemManager.Load -> call OnItemManagerLoadPost(this) before Ret
            var t = mod.GetType("ItemManager");
            var m = t.Methods.First(x => x.Name == "Load");
            bool already = m.Body.Instructions.Any(ins => (ins.Operand as MethodReference) != null && ((MethodReference)ins.Operand).Name == "OnItemManagerLoadPost");
            if (!already)
            {
                var il = m.Body.GetILProcessor();
                var rets = m.Body.Instructions.Where(x => x.OpCode == OpCodes.Ret).ToList();
                foreach (var ret in rets)
                {
                    var i0 = il.Create(OpCodes.Ldarg_0);
                    var i1 = il.Create(OpCodes.Call, mOnLoadPost);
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
                Console.WriteLine("Patched ItemManager.Load");
            }

            asm.Write(outputDll);
            Console.WriteLine("Wrote V4 patched assembly OK");
        }
        return 0;
    }
}
