#pragma once

#include "CoreMinimal.h"
#include "GameFramework/HUD.h"
#include "StarFallCharacter.h"
#include "StarFallGameMode.h"
#include "StarFallHUD.generated.h"

/** Canvas HUD (all C++): compass, current mission, captain's rank and health, context prompts, helm gauges. */
UCLASS()
class STARFALL_API AStarFallHUD : public AHUD
{
	GENERATED_BODY()
public:
	virtual void DrawHUD() override;
	virtual void BeginPlay() override;

	UPROPERTY(EditAnywhere, Category = "HUD") FText MissionTitle = NSLOCTEXT("StarFall", "MissionTitle", "Missão atual");
	UPROPERTY(EditAnywhere, Category = "HUD") FText MissionText = NSLOCTEXT("StarFall", "MissionFirst", "Encontra o Contramestre no Porto Estelar");

private:
	void BeginCapture();
	FString ShotPath; FTimerHandle ShotTimer; FTimerHandle CamTimer; FTimerHandle QuitTimer;
	void DrawCompass(float Yaw);
	void DrawMission(class AStarFallPlayerState* PS);
	void DrawDialogue(class AStarFallPlayerState* PS);
	void DrawCaptain(float Health01, class AStarFallPlayerState* PS);
	void DrawPrompt(const FString& Key, const FString& Text);
	void DrawHelm(class AStarFallShip* Ship);
	void Panel(float X, float Y, float W, float H, float Alpha = 0.45f);
	void Text(const FString& S, float X, float Y, const FLinearColor& C, float Scale = 1.f, bool bCentre = false);
	void DrawSelectionMenu();
};
