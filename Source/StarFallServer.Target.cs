using UnrealBuildTool;

// Dedicated server (needs a source build of the engine).
public class StarFallServerTarget : TargetRules
{
	public StarFallServerTarget(TargetInfo Target) : base(Target)
	{
		Type = TargetType.Server;
		DefaultBuildSettings = BuildSettingsVersion.Latest;
		IncludeOrderVersion = EngineIncludeOrderVersion.Latest;
		ExtraModuleNames.Add("StarFall");
	}
}
