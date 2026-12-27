using System.Runtime.Loader;
AssemblyLoadContext.Default.Resolving+=(context,name)=>{
    string path=Path.Combine(Environment.GetEnvironmentVariable("MEITOU_GAME_DIR")!,name.Name+".dll");
    return File.Exists(path)?context.LoadFromAssemblyPath(path):null;
};
RecoveryChecks.Run(Path.GetFullPath(args[0]));
