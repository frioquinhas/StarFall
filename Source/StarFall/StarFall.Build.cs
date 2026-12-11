using UnrealBuildTool;

public class StarFall : ModuleRules
{
	public StarFall(ReadOnlyTargetRules Target) : base(Target)
	{
		PCHUsage = PCHUsageMode.UseExplicitOrSharedPCHs;
		PublicDependencyModuleNames.AddRange(new string[] {
			"Core", "CoreUObject", "Engine", "InputCore", "EnhancedInput",
			"NetCore", "OnlineSubsystem", "OnlineSubsystemUtils", "Niagara", "RenderCore", "AssetRegistry"
		});
	}
}
