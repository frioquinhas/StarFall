#include "StarFallMissions.h"
#include "StarFallCharacter.h"
#include "StarFallShip.h"
#include "StarFallBoard.h"
#include "Components/CapsuleComponent.h"
#include "Components/SkeletalMeshComponent.h"
#include "Components/StaticMeshComponent.h"
#include "Components/PointLightComponent.h"
#include "Animation/AnimSequence.h"
#include "Engine/SkeletalMesh.h"
#include "Engine/StaticMesh.h"
#include "Materials/MaterialInterface.h"
#include "Materials/MaterialInstanceDynamic.h"
#include "EngineUtils.h"
#include "Net/UnrealNetwork.h"
#include "UObject/ConstructorHelpers.h"

// ------------------------------------------------------------------ mission catalogue
const TArray<FStarFallMissionDef>& AStarFallPlayerState::Catalog()
{
	static TArray<FStarFallMissionDef> C;
	if (C.Num()) return C;
	{
		FStarFallMissionDef M; M.Id = TEXT("m_contramestre"); M.Title = TEXT("Um capitão sem nome");
		M.Steps = {
			{ TEXT("Encontra o Contramestre no Porto Estelar"), TEXT("talk:Contramestre"), 1, TEXT("") },
			{ TEXT("Embarca no teu galeão (E junto ao casco)"), TEXT("board:ship"), 1,
			  TEXT("Então és tu o novo capitão. O galeão é teu, mas a Cidadela ainda não sabe o teu nome. Leva-o até lá.") },
			{ TEXT("Voa até à Cidadela Corsária"), TEXT("reach:Citadel"), 1, TEXT("") },
			{ TEXT("Regressa ao cais e fala com o Contramestre"), TEXT("talk:Contramestre"), 1, TEXT("") },
		};
		M.Gold = 500; M.Xp = 120; M.Next = TEXT("m_corrida");
		C.Add(M);
	}
	{
		FStarFallMissionDef M; M.Id = TEXT("m_corrida"); M.Title = TEXT("Corrida das argolas");
		M.Steps = {
			{ TEXT("Chama a prancha solar (B) e passa pelas 6 argolas na baía"), TEXT("ring:race"), 6,
			  TEXT("Os rapazes do cais apostam que não passas as seis argolas da baía na tua prancha. Mostra-lhes.") },
			{ TEXT("Volta ao Contramestre para receber a aposta"), TEXT("talk:Contramestre"), 1, TEXT("") },
		};
		M.Gold = 300; M.Xp = 80;
		C.Add(M);
	}
	return C;
}

AStarFallPlayerState::AStarFallPlayerState()
{
	PrimaryActorTick.bCanEverTick = true;
	PrimaryActorTick.TickInterval = 0.25f;
}

void AStarFallPlayerState::BeginPlay()
{
	Super::BeginPlay();
	if (HasAuthority() && MissionId.IsNone()) StartMission(TEXT("m_contramestre"));
}

const FStarFallMissionDef* AStarFallPlayerState::Mission() const
{
	for (const FStarFallMissionDef& M : Catalog()) if (M.Id == MissionId) return &M;
	return nullptr;
}

FString AStarFallPlayerState::ObjectiveText() const
{
	const FStarFallMissionDef* M = Mission();
	if (!M || !M->Steps.IsValidIndex(Step)) return TEXT("Explora o porto");
	const FStarFallObjective& O = M->Steps[Step];
	return O.Count > 1 ? FString::Printf(TEXT("%s (%d/%d)"), *O.Text, Progress, O.Count) : O.Text;
}

void AStarFallPlayerState::Say(const FString& Who, const FString& What)
{
	Speaker = Who; SpeakerLine = What;
	SpokeAt = GetWorld()->GetTimeSeconds();
}

void AStarFallPlayerState::StartMission(FName Id)
{
	MissionId = Id; Step = 0; Progress = 0;
	if (const FStarFallMissionDef* M = Mission())
	{
		Banner = FString::Printf(TEXT("Nova missão: %s"), *M->Title);
		BannerAt = GetWorld()->GetTimeSeconds();
	}
}

void AStarFallPlayerState::Notify(FName Event)
{
	if (!HasAuthority()) return;
	const FStarFallMissionDef* M = Mission();
	if (!M || !M->Steps.IsValidIndex(Step)) return;
	if (M->Steps[Step].Event != Event) return;
	if (++Progress >= M->Steps[Step].Count) Advance();
}

void AStarFallPlayerState::Advance()
{
	const FStarFallMissionDef* M = Mission();
	if (!M) return;
	++Step; Progress = 0;
	if (M->Steps.IsValidIndex(Step))
	{
		if (!M->Steps[Step].Line.IsEmpty()) Say(TEXT("Contramestre"), M->Steps[Step].Line);
		return;
	}
	// done: pay out, level up every 150 xp, chain the next one
	Gold += M->Gold; Xp += M->Xp;
	Level = 1 + Xp / 150;
	Banner = FString::Printf(TEXT("Missão concluída: %s   +%d dobrões"), *M->Title, M->Gold);
	BannerAt = GetWorld()->GetTimeSeconds();
	const FName Next = M->Next;
	if (!Next.IsNone())
	{
		MissionId = Next; Step = 0; Progress = 0;
		if (const FStarFallMissionDef* N = Mission())
			if (N->Steps.Num() && !N->Steps[0].Line.IsEmpty()) Say(TEXT("Contramestre"), N->Steps[0].Line);
	}
	else
	{
		MissionId = NAME_None;
	}
}

void AStarFallPlayerState::Tick(float Dt)
{
	Super::Tick(Dt);
	if (!HasAuthority()) return;
	const FStarFallMissionDef* M = Mission();
	if (!M || !M->Steps.IsValidIndex(Step)) return;
	const FName Ev = M->Steps[Step].Event;
	if (!Ev.ToString().StartsWith(TEXT("reach:"))) return;
	// "reach:<Tag>": the player's pawn within 450 m of an actor carrying that tag
	const FName Tag(*Ev.ToString().RightChop(6));
	APawn* P = GetPawn();
	if (!P) return;
	for (TActorIterator<AActor> It(GetWorld()); It; ++It)
	{
		if (It->ActorHasTag(Tag) && FVector::Dist(It->GetActorLocation(), P->GetActorLocation()) < 45000.f)
		{
			Notify(Ev);
			Say(TEXT("Vigia da Cidadela"), TEXT("Um galeão novo à vista! Que bandeira é essa, capitão? Volta ao porto, o Contramestre há-de querer saber."));
			break;
		}
	}
}

void AStarFallPlayerState::GetLifetimeReplicatedProps(TArray<FLifetimeProperty>& OutLifetimeProps) const
{
	Super::GetLifetimeReplicatedProps(OutLifetimeProps);
	DOREPLIFETIME(AStarFallPlayerState, MissionId);
	DOREPLIFETIME(AStarFallPlayerState, Step);
	DOREPLIFETIME(AStarFallPlayerState, Progress);
	DOREPLIFETIME(AStarFallPlayerState, Gold);
	DOREPLIFETIME(AStarFallPlayerState, Xp);
	DOREPLIFETIME(AStarFallPlayerState, Level);
	DOREPLIFETIME(AStarFallPlayerState, Speaker);
	DOREPLIFETIME(AStarFallPlayerState, SpeakerLine);
	DOREPLIFETIME(AStarFallPlayerState, SpokeAt);
	DOREPLIFETIME(AStarFallPlayerState, Banner);
	DOREPLIFETIME(AStarFallPlayerState, BannerAt);
}

// ------------------------------------------------------------------ NPC
AStarFallNPC::AStarFallNPC()
{
	bReplicates = true;
	Capsule = CreateDefaultSubobject<UCapsuleComponent>(TEXT("Capsule"));
	Capsule->InitCapsuleSize(34.f, 92.f);
	Capsule->SetCollisionProfileName(TEXT("Pawn"));
	RootComponent = Capsule;
	Body = CreateDefaultSubobject<USkeletalMeshComponent>(TEXT("Body"));
	Body->SetupAttachment(Capsule);
	Body->SetCollisionProfileName(TEXT("NoCollision"));
	// Placeholder body: the same baseline character used by the player.
	static ConstructorHelpers::FObjectFinder<USkeletalMesh> Mesh(TEXT("/Game/StarFall/Meshes/UnityArt/Props/MESHY_Capitao2F/MESHY_Capitao2F.MESHY_Capitao2F"));
	if (Mesh.Succeeded()) Body->SetSkeletalMeshAsset(Mesh.Object);
	Lines = {
		TEXT("Bem-vindo ao Porto Estelar, capitão. Aqui ninguém pergunta de onde vens, só o que trazes."),
		TEXT("Os ventos solares estão bons esta noite. Bom tempo para levantar âncora."),
	};
}

void AStarFallNPC::BeginPlay()
{
	Super::BeginPlay();
	USkeletalMesh* SM = Body->GetSkeletalMeshAsset();
	if (!SM) return;
	const FBoxSphereBounds B = SM->GetBounds();
	const float S = BodyHeight / FMath::Max(1.f, B.BoxExtent.Z * 2.f);
	Body->SetRelativeScale3D(FVector(S));
	Body->SetRelativeLocationAndRotation(FVector(0, 0, -Capsule->GetScaledCapsuleHalfHeight() - (B.Origin.Z - B.BoxExtent.Z) * S), FRotator(0, MeshYawOffset, 0));
	// hold a still pose from the rig's clip (the same mesh folder carries it)
	if (UAnimSequence* A = LoadObject<UAnimSequence>(nullptr, *FString::Printf(TEXT("%s_Anim.%s_Anim"), *SM->GetPackage()->GetName(), *SM->GetName())))
	{
		Body->SetAnimationMode(EAnimationMode::AnimationSingleNode);
		Body->PlayAnimation(A, false);
		Body->SetPlayRate(0.f);
		Body->SetPosition(PosePosition, false);
	}
}

void AStarFallNPC::Talk(AStarFallCharacter* Who)
{
	if (!HasAuthority() || !Who) return;
	AStarFallPlayerState* PS = Who->GetPlayerState<AStarFallPlayerState>();
	if (!PS) return;
	const FName Ev(*FString::Printf(TEXT("talk:%s"), *NpcName));
	const FName Before = PS->MissionId; const int32 StepBefore = PS->Step;
	PS->Notify(Ev);
	if (PS->MissionId == Before && PS->Step == StepBefore && Lines.Num())
	{	// nothing advanced: small talk
		PS->Say(NpcName, Lines[FMath::RandRange(0, Lines.Num() - 1)]);
	}
	// face the captain
	FRotator R = (Who->GetActorLocation() - GetActorLocation()).Rotation(); R.Pitch = 0; R.Roll = 0;
	SetActorRotation(R);
}

// ------------------------------------------------------------------ ring gate
AStarFallRing::AStarFallRing()
{
	PrimaryActorTick.bCanEverTick = true;
	PrimaryActorTick.TickInterval = 0.05f;
	RootComponent = CreateDefaultSubobject<USceneComponent>(TEXT("Root"));
	Light = CreateDefaultSubobject<UPointLightComponent>(TEXT("Light"));
	Light->SetupAttachment(RootComponent);
	Light->SetIntensityUnits(ELightUnits::Candelas);
	Light->SetIntensity(60.f);
	Light->SetLightColor(FLinearColor(1.f, 0.7f, 0.3f));
	Light->SetAttenuationRadius(1600.f);
	Light->SetCastShadows(false);
}

void AStarFallRing::BeginPlay()
{
	Super::BeginPlay();
	// a hoop of glowing beads standing up, facing the actor's X
	UStaticMesh* Sphere = LoadObject<UStaticMesh>(nullptr, TEXT("/Engine/BasicShapes/Sphere.Sphere"));
	UMaterialInterface* Glow = LoadObject<UMaterialInterface>(nullptr, TEXT("/Game/StarFall/Materials/M_Glow.M_Glow"));
	const int32 N = 28;
	for (int32 i = 0; i < N; ++i)
	{
		const float A = 2 * PI * i / N;
		UStaticMeshComponent* C = NewObject<UStaticMeshComponent>(this);
		C->SetStaticMesh(Sphere);
		if (Glow) C->SetMaterial(0, Glow);
		C->SetCollisionEnabled(ECollisionEnabled::NoCollision);
		C->SetCastShadow(false);
		C->SetupAttachment(RootComponent);
		C->SetRelativeLocation(FVector(0.f, FMath::Cos(A) * Radius, FMath::Sin(A) * Radius));
		C->SetRelativeScale3D(FVector(0.28f));
		C->RegisterComponent();
		Beads.Add(C);
	}
}

void AStarFallRing::Tick(float Dt)
{
	Super::Tick(Dt);
	if (!HasAuthority()) return;
	// anyone riding a board through the hoop's disc scores once
	for (TActorIterator<AStarFallBoard> It(GetWorld()); It; ++It)
	{
		AController* C = It->GetController();
		APlayerState* PS = C ? C->PlayerState : nullptr;
		if (!PS || Passed.Contains(PS)) continue;
		const FVector L = GetActorTransform().InverseTransformPosition(It->GetActorLocation());
		if (FMath::Abs(L.X) < 250.f && FVector2D(L.Y, L.Z).Size() < Radius)
		{
			Passed.Add(PS);
			if (AStarFallPlayerState* SPS = Cast<AStarFallPlayerState>(PS)) SPS->Notify(RaceEvent);
		}
	}
}
