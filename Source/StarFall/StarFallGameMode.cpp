#include "StarFallGameMode.h"
#include "StarFallShip.h"
#include "StarFallBoard.h"
#include "StarFallCharacter.h"
#include "StarFallHUD.h"
#include "StarFallMissions.h"
#include "StarFallPlayground.h"
#include "Camera/CameraActor.h"
#include "Components/SceneComponent.h"
#include "EngineUtils.h"
#include "GameFramework/PlayerStart.h"
#include "Kismet/GameplayStatics.h"
#include "Kismet/KismetSystemLibrary.h"
#include "UnrealClient.h"
#include "TimerManager.h"
#include "Misc/CommandLine.h"

AStarFallGameMode::AStarFallGameMode()
{
	DefaultPawnClass = AStarFallCharacter::StaticClass();
	HUDClass = AStarFallHUD::StaticClass();
	PlayerStateClass = AStarFallPlayerState::StaticClass();

	// ---- Baseline character (Fab animation pack); the packaging/menu is disabled for now. ----
	CharacterChoices.Add(FStarFallCharacterChoice{
		NSLOCTEXT("StarFall", "CharCapitao", "Capitão"),
		TEXT("/Game/StarFall/Meshes/UnityArt/Props/MESHY_Capitao2F/MESHY_Capitao2F.MESHY_Capitao2F"),
		TEXT("/Game/StarFall/Meshes/UnityArt/Props/MESHY_Capitao2F/MESHY_Capitao2F_Skeleton.MESHY_Capitao2F_Skeleton")
	});

	// ---- Ships are placeholders until the final models return. ----
	ShipChoices.Add(FStarFallShipChoice{
		NSLOCTEXT("StarFall", "ShipPlaceholder", "Navio (placeholder)"),
		TEXT("/Engine/BasicShapes/Cube.Cube"),
		TEXT("Navio Placeholder")
	});

	// Defaults: pick the first of each
	if (CharacterChoices.Num() > 0) SelectedCharacter = CharacterChoices[0];
	if (ShipChoices.Num() > 0) SelectedShip = ShipChoices[0];

	// Menu disabled for now: start the game directly with the default character/ship.
	bWaitingForChoice = false;
}

AStarFallSpaceGameMode::AStarFallSpaceGameMode()
{
	DefaultPawnClass = AStarFallShip::StaticClass();
}

void AStarFallGameMode::StartPlay()
{
	Super::StartPlay();
	if (GetWorld()->GetMapName().Contains(TEXT("L_BoardPlayground")))
	{
		// Keep the training course clear of the pier's large ship meshes and give the player
		// a straight approach to the first hurdle, regardless of the authored PlayerStart.
		const FVector TrainingOrigin(1000000.f, 1000000.f, 0.f);
		if (APlayerController* PC = UGameplayStatics::GetPlayerController(GetWorld(), 0))
		{
			PC->SetControlRotation(FRotator::ZeroRotator);
			if (APawn* PlayerPawn = PC->GetPawn())
			{
				PlayerPawn->SetActorLocation(TrainingOrigin + FVector(-1800.f, 0.f, 88.f), false, nullptr, ETeleportType::TeleportPhysics);
				PlayerPawn->SetActorRotation(FRotator::ZeroRotator);
			}
		}
		FActorSpawnParameters PlaygroundParams;
		PlaygroundParams.SpawnCollisionHandlingOverride = ESpawnActorCollisionHandlingMethod::AlwaysSpawn;
		GetWorld()->SpawnActor<AStarFallPlayground>(AStarFallPlayground::StaticClass(), TrainingOrigin, FRotator::ZeroRotator, PlaygroundParams);
	}
	// If we're waiting for a choice, don't auto-spawn yet; the menu will call ConfirmSelection().
	if (bWaitingForChoice) return;
	BeginCapture();   // server-side test hooks (-sfboard); screenshots are taken by each client's HUD
}

AActor* AStarFallGameMode::ChoosePlayerStart_Implementation(AController* Player)
{
	if (GetWorld() && GetWorld()->GetMapName().Contains(TEXT("L_BoardPlayground")))
	{
		const FVector TrainingStart(998200.f, 1000000.f, 88.f);
		for (TActorIterator<APlayerStart> It(GetWorld()); It; ++It)
		{
			if (It->GetRootComponent()) It->GetRootComponent()->SetMobility(EComponentMobility::Movable);
			It->SetActorLocation(TrainingStart);
			It->SetActorRotation(FRotator::ZeroRotator);
			UE_LOG(LogTemp, Display, TEXT("StarFall playground PlayerStart moved to %s"), *TrainingStart.ToString());
			return *It;
		}
	}
	return Super::ChoosePlayerStart_Implementation(Player);
}

void AStarFallGameMode::ConfirmSelection()
{
	if (!bWaitingForChoice) return;
	bWaitingForChoice = false;
	// Apply the chosen character mesh to the default pawn class settings so the spawned character uses it.
	SelectedCharacter = CharacterChoices[CharacterIndex];
	SelectedShip = ShipChoices[ShipIndex];
	// The pawn may already exist behind the menu; apply the choice to it right away.
	if (APlayerController* PC = UGameplayStatics::GetPlayerController(GetWorld(), 0))
	{
		if (AStarFallCharacter* Ch = Cast<AStarFallCharacter>(PC->GetPawn()))
		{
			Ch->ApplyCharacterChoice(SelectedCharacter);
		}
	}
	BeginCapture();
}

void AStarFallGameMode::MenuMove(int32 Delta)
{
	if (MenuStep == 0)
	{
		CharacterIndex = FMath::Clamp(CharacterIndex + Delta, 0, CharacterChoices.Num() - 1);
		SelectedCharacter = CharacterChoices[CharacterIndex];
	}
	else if (MenuStep == 1)
	{
		ShipIndex = FMath::Clamp(ShipIndex + Delta, 0, ShipChoices.Num() - 1);
		SelectedShip = ShipChoices[ShipIndex];
	}
}

void AStarFallGameMode::MenuNextStep()
{
	if (!bWaitingForChoice) return;
	if (MenuStep < 1)
	{
		MenuStep++;
	}
	else
	{
		// Enter on the ship step starts the game.
		ConfirmSelection();
	}
}

void AStarFallGameMode::MenuPrevStep()
{
	if (MenuStep > 0) MenuStep--;
}

void AStarFallGameMode::BeginCapture()
{
	UWorld* World = GetWorld();
	// -sfboard=: board the nearest ship after s seconds and sail ahead with a gentle turn (flight test)
	float BoardAt = -1.f;
	if (FParse::Value(FCommandLine::Get(), TEXT("sfboard="), BoardAt) && BoardAt >= 0.f)
	{
		FTimerHandle H;
		World->GetTimerManager().SetTimer(H, FTimerDelegate::CreateWeakLambda(this, [this]()
		{
			APlayerController* PC = UGameplayStatics::GetPlayerController(GetWorld(), 0);
			AStarFallCharacter* Ch = PC ? Cast<AStarFallCharacter>(PC->GetPawn()) : nullptr;
			AStarFallShip* Ship = nullptr;
			for (TActorIterator<AStarFallShip> It(GetWorld()); It && Ch; ++It) { Ship = *It; break; }   // test: the first ship, wherever it is
			UE_LOG(LogTemp, Display, TEXT("SFShot: board %s"), Ship ? *Ship->GetName() : TEXT("none in reach"));
			if (Ship && Ship->Board(Ch)) Ship->DebugControls(1.f, FVector2D(0.15f, 0.08f));
		}), BoardAt, false);
	}
	// -sftalk=: walk up to the nearest NPC and talk (mission test)
	float TalkAt = -1.f;
	if (FParse::Value(FCommandLine::Get(), TEXT("sftalk="), TalkAt) && TalkAt >= 0.f)
	{
		FTimerHandle H3;
		World->GetTimerManager().SetTimer(H3, FTimerDelegate::CreateWeakLambda(this, [this]()
		{
			APlayerController* PC = UGameplayStatics::GetPlayerController(GetWorld(), 0);
			AStarFallCharacter* Ch = PC ? Cast<AStarFallCharacter>(PC->GetPawn()) : nullptr;
			TActorIterator<AStarFallNPC> It(GetWorld());
			if (!Ch || !It) return;
			const FVector To = It->GetActorLocation() + It->GetActorForwardVector() * 200.f;
			Ch->SetActorLocation(FVector(To.X, To.Y, Ch->GetActorLocation().Z));
			Ch->ServerInteract();
			UE_LOG(LogTemp, Display, TEXT("SFShot: talked to %s"), *It->NpcName);
		}), TalkAt, false);
	}
	// -sfride=: call the solar board after s seconds and carve away from the pier (board test)
	float RideAt = -1.f;
	if (FParse::Value(FCommandLine::Get(), TEXT("sfride="), RideAt) && RideAt >= 0.f)
	{
		FTimerHandle H2;
		World->GetTimerManager().SetTimer(H2, FTimerDelegate::CreateWeakLambda(this, [this]()
		{
			APlayerController* PC = UGameplayStatics::GetPlayerController(GetWorld(), 0);
			AStarFallCharacter* Ch = PC ? Cast<AStarFallCharacter>(PC->GetPawn()) : nullptr;
			if (!Ch) return;
			Ch->RideBoard();
			if (AStarFallBoard* B = Cast<AStarFallBoard>(PC->GetPawn())) { B->SetActorLocation(B->GetActorLocation() + FVector(6000.f, -6000.f, 800.f)); float St = 0.15f; FParse::Value(FCommandLine::Get(), TEXT("sfsteer="), St); float Thr = 1.f; FParse::Value(FCommandLine::Get(), TEXT("sfthr="), Thr); B->DebugControls(FVector2D(St, Thr), false, Thr > 0.f ? 0.35f : 0.f); UE_LOG(LogTemp, Display, TEXT("SFShot: riding")); }
		}), RideAt, false);
	}
}
