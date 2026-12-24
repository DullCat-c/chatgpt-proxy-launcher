using System;
using System.Reflection;
class PublishedTest {
    public static int Main(string[] args){
        var asm=Assembly.LoadFile(args[0]);
        Console.WriteLine(asm.EntryPoint.DeclaringType.FullName);
        if(asm.EntryPoint.DeclaringType.FullName!="RepairApp")return 1;
        var state=asm.GetType("Fix").GetMethod("Inspect").Invoke(null,null);
        foreach(string name in new[]{"Label","Mode","Title","Detail"})Console.WriteLine(state.GetType().GetField(name).GetValue(state));
        return state.GetType().GetField("Mode").GetValue(state).ToString()=="Ready"?0:1;
    }
}
