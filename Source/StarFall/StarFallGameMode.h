#pragma once

#include "CoreMinimal.h"
#include "GameFramework/GameModeBase.h"
#include "StarFallCharacter.h"
#include "StarFallShip.h"
#include "StarFallGameMode.generated.h"

/** Available ship choices (set from the pre-game menu). */
USTRUCT(BlueprintType)
struct FStarFallShipChoice
{
	GENERATED_BODY()

	UPROPERTY(EditAnywhere, BlueprintReadOnly) FText DisplayName;
	UPROPERTY(EditAnywhere, BlueprintReadOnly) FString MeshPath;
	UPROPERTY(EditAnywhere, BlueprintReadOnly) FString ShipName;
};

UCLASS()
class STARFALL_API AStarFallGameMode : public AGameModeBase
{
	GENERATED_BODY()
public:
	AStarFallGameMode();

	/** Seed of the procedural universe; every client derives the same galaxy from it. */
	UPROPERTY(EditAnywhere, BlueprintReadOnly, Category = "StarFall")
	int64 UniverseSeed = 1337;

	/** Player's chosen character (set by the pre-game menu). */
	UPROPERTY(EditAnywhere, BlueprintReadWrite, Category = "Selection") FStarFallCharacterChoice SelectedCharacter;
	/** Player's chosen ship (set by the pre-game menu). */
	UPROPERTY(EditAnywhere, BlueprintReadWrite, Category = "Selection") FStarFallShipChoice SelectedShip;

	/** All available character choices. */
	UPROPERTY(EditAnywhere, BlueprintReadOnly, Category = "Selection") TArray<FStarFallCharacterChoice> CharacterChoices;
	/** All available ship choices. */
	UPROPERTY(EditAnywhere, BlueprintReadOnly, Category = "Selection") TArray<FStarFallShipChoice> ShipChoices;

	/** Current menu selection indices. */
	UPROPERTY(Transient) int32 CharacterIndex = 0;
	UPROPERTY(Transient) int32 ShipIndex = 0;
	/** 0 = choosing character, 1 = choosing ship, 2 = confirmed. */
	UPROPERTY(Transient) int32 MenuStep = 0;

	/** Whether the pre-game menu is still waiting for a choice. */
	UPROPERTY(Transient) bool bWaitingForChoice = true;

	virtual void StartPlay() override;
	virtual AActor* ChoosePlayerStart_Implementation(AController* Player) override;

	/** Call from the menu once the player has picked a character/ship to begin play. */
	UFUNCTION(BlueprintCallable, Category = "Selection") void ConfirmSelection();
	/** Navigate the pre-game menu (called from the character's input when waiting for choice). */
	UFUNCTION(BlueprintCallable, Category = "Selection") void MenuMove(int32 Delta);
	UFUNCTION(BlueprintCallable, Category = "Selection") void MenuNextStep();
	UFUNCTION(BlueprintCallable, Category = "Selection") void MenuPrevStep();

private:
	/** Capture mode for the look review: -sfshot=<file.png> [-sfcam=<CameraActor tag>] [-sfdelay=<seconds>]. */
	void BeginCapture();
	FString ShotPath;
	FTimerHandle ShotTimer;
	FTimerHandle CamTimer;
	FTimerHandle QuitTimer;
};

/** Space look-test / flight maps: the player spawns in a ship. Must come after AStarFallGameMode. */
UCLASS()
class STARFALL_API AStarFallSpaceGameMode : public AStarFallGameMode
{
	GENERATED_BODY()
public:
	AStarFallSpaceGameMode();
};
