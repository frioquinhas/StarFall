#include "StarFallHUD.h"
#include "StarFallCharacter.h"
#include "StarFallShip.h"
#include "StarFallMissions.h"
#include "StarFallBoard.h"
#include "StarFallGameMode.h"
#include "Engine/Canvas.h"
#include "Engine/Engine.h"
#include "Engine/Font.h"
#include "CanvasItem.h"
#include "Camera/CameraActor.h"
#include "EngineUtils.h"
#include "UnrealClient.h"
#include "TimerManager.h"
#include "Misc/CommandLine.h"

namespace
{
	const FLinearColor Gold(1.f, 0.78f, 0.38f, 1.f);
	const FLinearColor Ink(0.92f, 0.94f, 1.f, 1.f);
	const FLinearColor Dim(0.65f, 0.7f, 0.8f, 0.9f);
}

void AStarFallHUD::Panel(float X, float Y, float W, float H, float Alpha)
{
	FCanvasTileItem T(FVector2D(X, Y), FVector2D(W, H), FLinearColor(0.01f, 0.015f, 0.03f, Alpha));
	T.BlendMode = SE_BLEND_Translucent;
	Canvas->DrawItem(T);
}

void AStarFallHUD::Text(const FString& S, float X, float Y, const FLinearColor& C, float Scale, bool bCentre)
{
	UFont* F = GEngine->GetLargeFont();
	FCanvasTextItem T(FVector2D(X, Y), FText::FromString(S), F, C);
	T.Scale = FVector2D(Scale);
	T.bCentreX = bCentre;
	T.EnableShadow(FLinearColor(0, 0, 0, 0.8f));
	Canvas->DrawItem(T);
}

void AStarFallHUD::DrawSelectionMenu()
{
	AStarFallGameMode* GM = GetWorld()->GetAuthGameMode<AStarFallGameMode>();
	if (!GM || !GM->bWaitingForChoice) return;

	const float CX = Canvas->ClipX * 0.5f;
	const float CY = Canvas->ClipY * 0.5f;

	// Darken the background behind the menu.
	Panel(0.f, 0.f, Canvas->ClipX, Canvas->ClipY, 0.75f);

	// Title
	Panel(CX - 260.f, CY - 240.f, 520.f, 80.f, 0.85f);
	Text(TEXT("STARFALL - Infinite Space Pirates"), CX, CY - 215.f, Gold, 1.4f, true);

	if (GM->MenuStep == 0)
	{
		// ---- Character selection ----
		Panel(CX - 260.f, CY - 140.f, 520.f, 44.f, 0.7f);
		Text(TEXT("ESCOLHA O SEU PERSONAGEM"), CX, CY - 120.f, Ink, 1.1f, true);

		const int32 StartY = CY - 60.f;
		const float RowH = 44.f;
		for (int32 i = 0; i < GM->CharacterChoices.Num(); ++i)
		{
			const FString& Name = GM->CharacterChoices[i].DisplayName.ToString();
			const bool bSelected = (i == GM->CharacterIndex);
			const float Y = StartY + i * RowH;
			Panel(CX - 240.f, Y - 6.f, 480.f, RowH - 4.f, bSelected ? 0.6f : 0.3f);
			Text(Name, CX, Y - 4.f, bSelected ? Gold : Ink, 0.95f, true);
		}

		// Hint
		Text(TEXT("Cima / Baixo para navegar    Enter para confirmar    Esc para voltar"), CX, Canvas->ClipY - 80.f, Dim, 0.7f, true);
	}
	else if (GM->MenuStep == 1)
	{
		// ---- Ship selection ----
		Panel(CX - 260.f, CY - 140.f, 520.f, 44.f, 0.7f);
		Text(TEXT("ESCOLHA O SEU NAVE"), CX, CY - 120.f, Ink, 1.1f, true);

		const int32 StartY = CY - 60.f;
		const float RowH = 44.f;
		for (int32 i = 0; i < GM->ShipChoices.Num(); ++i)
		{
			const FString& Name = GM->ShipChoices[i].DisplayName.ToString();
			const bool bSelected = (i == GM->ShipIndex);
			const float Y = StartY + i * RowH;
			Panel(CX - 240.f, Y - 6.f, 480.f, RowH - 4.f, bSelected ? 0.6f : 0.3f);
			Text(Name, CX, Y - 4.f, bSelected ? Gold : Ink, 0.95f, true);
		}

		// Hint
		Text(TEXT("Cima / Baixo para navegar    Enter para confirmar    Esc para voltar"), CX, Canvas->ClipY - 80.f, Dim, 0.7f, true);
	}
}

void AStarFallHUD::DrawHUD()
{
	Super::DrawHUD();
	if (!Canvas) return;

	// If the pre-game menu is open, draw it and skip the normal HUD.
	if (AStarFallGameMode* GM = GetWorld()->GetAuthGameMode<AStarFallGameMode>())
	{
		if (GM->bWaitingForChoice)
		{
			DrawSelectionMenu();
			return;
		}
	}

	APlayerController* PC = GetOwningPlayerController();
	APawn* P = PC ? PC->GetPawn() : nullptr;
	if (!P) return;

	DrawCompass(Cast<AStarFallShip>(P) ? P->GetActorRotation().Yaw : PC->GetControlRotation().Yaw);
	AStarFallPlayerState* PS = PC->GetPlayerState<AStarFallPlayerState>();
	DrawMission(PS);
	DrawCaptain(1.f, PS);
	DrawDialogue(PS);

	if (AStarFallCharacter* C = Cast<AStarFallCharacter>(P))
	{
		const float CX = Canvas->ClipX * 0.5f;
		const float CY = Canvas->ClipY * 0.5f;
		const float Gap = C->IsAiming() ? 9.f : 3.f;
		const float Arm = C->IsAiming() ? 8.f : 4.f;
		FCanvasLineItem CrosshairA(FVector2D(CX - Gap - Arm, CY), FVector2D(CX - Gap, CY));
		FCanvasLineItem CrosshairB(FVector2D(CX + Gap, CY), FVector2D(CX + Gap + Arm, CY));
		FCanvasLineItem CrosshairC(FVector2D(CX, CY - Gap - Arm), FVector2D(CX, CY - Gap));
		FCanvasLineItem CrosshairD(FVector2D(CX, CY + Gap), FVector2D(CX, CY + Gap + Arm));
		for (FCanvasLineItem* L : { &CrosshairA, &CrosshairB, &CrosshairC, &CrosshairD })
		{
			L->SetColor(C->IsAiming() ? Gold : Ink);
			L->LineThickness = 2.f;
			Canvas->DrawItem(*L);
		}
		Panel(Canvas->ClipX - 210.f, Canvas->ClipY - 112.f, 170.f, 48.f, 0.48f);
		Text(FString::Printf(TEXT("BLASTER  %02d / %02d"), C->GetBlasterAmmo(), C->GetBlasterMagazineSize()), Canvas->ClipX - 194.f, Canvas->ClipY - 96.f, Gold, 0.78f);
		Text(TEXT("Shift correr   Ctrl agachar   Espaço saltar / muro   Q sacar / guardar blaster"), 40.f, Canvas->ClipY - 128.f, Dim, 0.58f);
		if (AStarFallNPC* N = C->FindTalkableNPC())
		{
			DrawPrompt(TEXT("E"), FString::Printf(TEXT("Falar com %s"), *N->NpcName));
		}
		else if (AStarFallShip* S = C->FindBoardableShip())
		{
			DrawPrompt(TEXT("E"), FString::Printf(TEXT("Embarcar no %s"), *S->ShipName.ToString()));
		}
		else
		{
			Text(TEXT("[B] prancha solar"), Canvas->ClipX - 260.f, Canvas->ClipY - 50.f, Dim, 0.7f, false);
		}
	}
	else if (AStarFallBoard* B = Cast<AStarFallBoard>(P))
	{
		const float X = Canvas->ClipX * 0.5f, Y = Canvas->ClipY - 90.f;
		Panel(X - 240.f, Y - 14.f, 480.f, 88.f, 0.4f);
		Text(FString::Printf(TEXT("%.0f km/h    altitude %.0f m"), B->Speed * 0.036f, (B->GetActorLocation().Z + 160.f) / 100.f), X, Y, Ink, 1.1f, true);
		Text(TEXT("W acelera   A/D curva   rato orbita   roda zoom / 1a pessoa"), X, Y + 29.f, Dim, 0.56f, true);
		Text(TEXT("Espaço/Ctrl altitude   Shift turbo   B sair"), X, Y + 53.f, Dim, 0.56f, true);
	}
	else if (AStarFallShip* S = Cast<AStarFallShip>(P))
	{
		DrawHelm(S);
	}
}

void AStarFallHUD::DrawCompass(float Yaw)
{
	// a ring with the cardinal letters turning around a fixed north-up arrow, top right like the concept frame
	const float R = 0.055f * Canvas->ClipY;
	const FVector2D C(Canvas->ClipX - R * 1.6f, R * 1.6f);
	const int32 Seg = 48;
	for (int32 i = 0; i < Seg; ++i)
	{
		const float A0 = 2 * PI * i / Seg, A1 = 2 * PI * (i + 1) / Seg;
		FCanvasLineItem L(C + R * FVector2D(FMath::Cos(A0), FMath::Sin(A0)), C + R * FVector2D(FMath::Cos(A1), FMath::Sin(A1)));
		L.SetColor(FLinearColor(0.85f, 0.9f, 1.f, 0.7f)); L.LineThickness = 1.5f;
		Canvas->DrawItem(L);
	}
	// the world's "north" is -Y (the pier heads that way): heading 0 = looking along -Y
	const float Heading = FMath::DegreesToRadians(Yaw + 90.f);
	const TCHAR* Names[4] = { TEXT("N"), TEXT("E"), TEXT("S"), TEXT("O") };
	for (int32 k = 0; k < 4; ++k)
	{
		const float A = -Heading + k * PI * 0.5f - PI * 0.5f;
		Text(Names[k], C.X + FMath::Cos(A) * R * 1.25f, C.Y + FMath::Sin(A) * R * 1.25f - 9.f, k == 0 ? Gold : Ink, 0.8f, true);
	}
	FCanvasTriangleItem Tri(C + FVector2D(0, -R * 0.55f), C + FVector2D(-R * 0.18f, R * 0.25f), C + FVector2D(R * 0.18f, R * 0.25f), GWhiteTexture);
	Tri.SetColor(FLinearColor(1.f, 0.35f, 0.25f, 0.9f));
	Canvas->DrawItem(Tri);
}

void AStarFallHUD::DrawMission(AStarFallPlayerState* PS)
{
	if (PS)
	{
		const FStarFallMissionDef* M = PS->Mission();
		MissionTitle = FText::FromString(M ? M->Title : FString(TEXT("Missão atual")));
		MissionText = FText::FromString(PS->ObjectiveText());
	}
	const float X = Canvas->ClipX - 0.30f * Canvas->ClipX, Y = 0.16f * Canvas->ClipY;
	Panel(X - 14.f, Y - 8.f, 0.30f * Canvas->ClipX - 20.f, 64.f, 0.35f);
	Text(MissionTitle.ToString() + TEXT(":"), X, Y, Gold, 1.0f);
	Text(TEXT("◆ ") + MissionText.ToString(), X, Y + 28.f, Ink, 0.85f);
}

void AStarFallHUD::DrawCaptain(float Health01, AStarFallPlayerState* PS)
{
	const float X = 40.f, Y = Canvas->ClipY - 92.f, W = 280.f;
	const int32 Lv = PS ? PS->Level : 1;
	Text(FString::Printf(TEXT("Nv. %d | Capitão      %d dobrões"), Lv, PS ? PS->Gold : 0), X, Y, Ink, 0.85f);
	Panel(X, Y + 30.f, W, 9.f, 0.6f);
	FCanvasTileItem Hp(FVector2D(X, Y + 30.f), FVector2D(W * Health01, 9.f), FLinearColor(0.75f, 0.12f, 0.1f, 0.95f));
	Canvas->DrawItem(Hp);
	Panel(X, Y + 44.f, W, 5.f, 0.6f);
	FCanvasTileItem Xp(FVector2D(X, Y + 44.f), FVector2D(W * (PS ? FMath::Max(0.03f, (PS->Xp % 150) / 150.f) : 0.03f), 5.f), FLinearColor(0.2f, 0.75f, 0.85f, 0.95f));
	Canvas->DrawItem(Xp);
}

void AStarFallHUD::DrawPrompt(const FString& Key, const FString& S)
{
	const float CX = Canvas->ClipX * 0.5f, Y = Canvas->ClipY * 0.86f;
	const float W = 26.f * S.Len() * 0.5f + 80.f;
	Panel(CX - W * 0.5f, Y - 8.f, W, 44.f, 0.55f);
	Text(FString::Printf(TEXT("[%s]  %s"), *Key, *S), CX, Y, Ink, 1.0f, true);
}

void AStarFallHUD::DrawHelm(AStarFallShip* Ship)
{
	const float X = Canvas->ClipX * 0.5f, Y = Canvas->ClipY - 110.f;
	Panel(X - 180.f, Y - 10.f, 360.f, 92.f, 0.45f);
	Text(Ship->ShipName.ToString(), X, Y, Gold, 0.95f, true);
	Text(FString::Printf(TEXT("%.0f nós"), Ship->GetSpeed() * 0.0194384f), X, Y + 26.f, Ink, 1.1f, true);   // cm/s -> knots
	// throttle lever
	const float T = Ship->GetThrottle();
	Panel(X - 140.f, Y + 62.f, 280.f, 8.f, 0.7f);
	FCanvasTileItem L(FVector2D(X - 140.f + 280.f * (0.3f / 1.3f), Y + 62.f), FVector2D(280.f * T / 1.3f, 8.f), T >= 0 ? Gold : FLinearColor(0.4f, 0.6f, 1.f, 1.f));
	Canvas->DrawItem(L);
	Text(TEXT("W/S vela   rato/A-D leme   Espaço/Ctrl subir/descer   Shift vento   E sair"), X, Y + 76.f, Dim, 0.6f, true);
}

void AStarFallHUD::BeginPlay()
{
	Super::BeginPlay();
	if (FParse::Value(FCommandLine::Get(), TEXT("sfshot="), ShotPath)) BeginCapture();
}

void AStarFallHUD::BeginCapture()
{
	FString CamTag = TEXT("Shot");
	FParse::Value(FCommandLine::Get(), TEXT("sfcam="), CamTag);
	float Delay = 6.f;
	FParse::Value(FCommandLine::Get(), TEXT("sfdelay="), Delay);

	UWorld* World = GetWorld();
	// Re-apply the shot camera every half second: possession resets the view target to the pawn.
	World->GetTimerManager().SetTimer(CamTimer, FTimerDelegate::CreateWeakLambda(this, [this, CamTag]()
	{
		APlayerController* PC = GetOwningPlayerController();
		if (!PC) return;
		if (PC->PlayerCameraManager)
		{
			UE_LOG(LogTemp, Display, TEXT("SFShot: pawn=%s at %s view %s rot %s"), PC->GetPawn() ? *PC->GetPawn()->GetClass()->GetName() : TEXT("none"),
				PC->GetPawn() ? *PC->GetPawn()->GetActorLocation().ToString() : TEXT("-"),
				*PC->PlayerCameraManager->GetCameraLocation().ToString(), *PC->PlayerCameraManager->GetCameraRotation().ToString());
		}
		for (TActorIterator<ACameraActor> It(GetWorld()); It; ++It)
		{
			if (It->ActorHasTag(FName(*CamTag)))
			{
				if (PC->GetViewTarget() != *It)
				{
					UE_LOG(LogTemp, Display, TEXT("SFShot: view target -> %s at %s"), *It->GetName(), *It->GetActorLocation().ToString());
					PC->SetViewTarget(*It);
				}
				if (APawn* P = PC->GetPawn()) P->SetActorHiddenInGame(true);
				break;
			}
		}
		UE_LOG(LogTemp, Verbose, TEXT("SFShot tick"));
	}), 0.5f, true);
	int32 N = 0; for (TActorIterator<ACameraActor> It(World); It; ++It) { ++N; UE_LOG(LogTemp, Display, TEXT("SFShot: camera %s tags=%d"), *It->GetName(), It->Tags.Num()); }
	UE_LOG(LogTemp, Display, TEXT("SFShot: %d cameras, want tag %s"), N, *CamTag);

	World->GetTimerManager().SetTimer(ShotTimer, FTimerDelegate::CreateWeakLambda(this, [this]()
	{
		FScreenshotRequest::RequestScreenshot(ShotPath, !FParse::Param(FCommandLine::Get(), TEXT("sfnoui")), false);
		GetWorld()->GetTimerManager().SetTimer(QuitTimer, FTimerDelegate::CreateWeakLambda(this, [this]()
		{
			FPlatformMisc::RequestExit(false, TEXT("SFShot"));
		}), 2.f, false);
	}), Delay, false);
}


void AStarFallHUD::DrawDialogue(AStarFallPlayerState* PS)
{
	if (!PS) return;
	const float Now = GetWorld()->GetTimeSeconds();
	// replicated server times are close enough to the client clock for a few seconds of text
	if (Now - PS->SpokeAt < 7.f && !PS->SpeakerLine.IsEmpty())
	{
		const float W = FMath::Min(Canvas->ClipX * 0.6f, 1100.f), X = (Canvas->ClipX - W) * 0.5f, Y = Canvas->ClipY * 0.70f;
		Panel(X, Y, W, 78.f, 0.55f);
		Text(PS->Speaker, X + 18.f, Y + 8.f, Gold, 0.85f);
		Text(PS->SpeakerLine, X + 18.f, Y + 38.f, Ink, 0.75f);
	}
	if (Now - PS->BannerAt < 5.f && !PS->Banner.IsEmpty())
	{
		Text(PS->Banner, Canvas->ClipX * 0.5f, Canvas->ClipY * 0.22f, Gold, 1.4f, true);
	}
}
