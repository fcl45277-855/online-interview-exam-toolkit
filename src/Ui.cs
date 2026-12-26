using System.Reflection;

[assembly: AssemblyTitle(Ui.Name)]
[assembly: AssemblyProduct(Ui.Name)]
[assembly: AssemblyVersion("1.3.0.0")]
[assembly: AssemblyFileVersion("1.3.0.0")]

internal static class Ui
{
#if ENGLISH
    public const string Name = "Online Interview & Exam Toolkit";
    public static readonly bool English = true;
#else
    public const string Name = "线上面试笔试神器";
    public static readonly bool English = false;
#endif
    public static string Pick(string zh, string en) { return English ? en : zh; }
}
