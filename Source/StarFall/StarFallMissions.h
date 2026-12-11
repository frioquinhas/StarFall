#pragma once

#include "CoreMinimal.h"
#include "GameFramework/PlayerState.h"
#include "GameFramework/Actor.h"
#include "StarFallMissions.generated.h"

class USkeletalMeshComponent;
class UCapsuleComponent;
class UStaticMeshComponent;
class UPointLightComponent;
class UAnimSequence;

/** One objective of a mission: what the player must do, and how the game recognises it. */
USTRUCT()
struct FStarFallObjective
{
	GENERATED_BODY()
	FString Text;      // shown on the HUD
	FName Event;       // e.g. talk:Contramestre, board:ship, reach:Citadel, ring:race
	int32 Count = 1;   // how many such events
	FString Line;      // what the giver says when this step starts (optional)
};

USTRUCT()
struct FStarFallMissionDef
{
	GENERATED_BODY()
	FName Id;
	FString Title;
	TArray<FStarFallObjective> Steps;
	int32 Gold = 0;
	int32 Xp = 0;
	FName Next;        // mission that follows (chain)
};

/** Per-player progress (server-authoritative, replicated to everyone for the scoreboard and the owner's HUD). */
UCLASS()
class STARFALL_API AStarFallPlayerState : public APlayerState
{
	GENERATED_BODY()
public:
	AStarFallPlayerState();
	virtual void BeginPlay() override;
	virtual void Tick(float DeltaSeconds) override;
	virtual void GetLifetimeReplicatedProps(TArray<FLifetimeProperty>& OutLifetimeProps) const override;

	UPROPERTY(Replicated) FName MissionId;
	UPROPERTY(Replicated) int32 Step = 0;
	UPROPERTY(Replicated) int32 Progress = 0;
	UPROPERTY(Replicated) int32 Gold = 0;
	UPROPERTY(Replicated) int32 Xp = 0;
	UPROPERTY(Replicated) int32 Level = 1;
	/** The last thing someone said to this player, and when (server time) - the HUD shows it for a while. */
	UPROPERTY(Replicated) FString Speaker;
	UPROPERTY(Replicated) FString SpeakerLine;
	UPROPERTY(Replicated) float SpokeAt = -100.f;
	UPROPERTY(Replicated) FString Banner;
	UPROPERTY(Replicated) float BannerAt = -100.f;

	/** Server: something happened that objectives may be waiting for. */
	void Notify(FName Event);
	void Say(const FString& Who, const FString& What);

	const FStarFallMissionDef* Mission() const;
	FString ObjectiveText() const;

	static const TArray<FStarFallMissionDef>& Catalog();

private:
	void StartMission(FName Id);
	void Advance();
	float ReachTimer = 0.f;
};

/** A dock NPC the captain can talk to (E). Plays its idle pose, has a name and a few lines. */
UCLASS()
class STARFALL_API AStarFallNPC : public AActor
{
	GENERATED_BODY()
public:
	AStarFallNPC();
	virtual void BeginPlay() override;

	UPROPERTY(VisibleAnywhere) TObjectPtr<UCapsuleComponent> Capsule;
	UPROPERTY(VisibleAnywhere) TObjectPtr<USkeletalMeshComponent> Body;
	UPROPERTY(EditAnywhere, Category = "NPC") FString NpcName = TEXT("Contramestre");
	UPROPERTY(EditAnywhere, Category = "NPC") TArray<FString> Lines;
	UPROPERTY(EditAnywhere, Category = "NPC") float BodyHeight = 185.f;
	UPROPERTY(EditAnywhere, Category = "NPC") float MeshYawOffset = -90.f;
	UPROPERTY(EditAnywhere, Category = "NPC") float PosePosition = 0.6f;

	/** Server: the player spoke to me. */
	void Talk(class AStarFallCharacter* Who);
};

/** A glowing ring gate for board races: fly through it to score. */
UCLASS()
class STARFALL_API AStarFallRing : public AActor
{
	GENERATED_BODY()
public:
	AStarFallRing();
	virtual void BeginPlay() override;
	virtual void Tick(float DeltaSeconds) override;

	UPROPERTY(EditAnywhere, Category = "Ring") float Radius = 450.f;
	UPROPERTY(EditAnywhere, Category = "Ring") int32 Order = 0;
	UPROPERTY(EditAnywhere, Category = "Ring") FName RaceEvent = TEXT("ring:race");
	UPROPERTY(VisibleAnywhere) TObjectPtr<UPointLightComponent> Light;
private:
	UPROPERTY() TArray<TObjectPtr<UStaticMeshComponent>> Beads;
	TSet<TWeakObjectPtr<APlayerState>> Passed;
};
