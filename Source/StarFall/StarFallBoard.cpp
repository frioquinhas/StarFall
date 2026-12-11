#include "StarFallBoard.h"
#include "DrawDebugHelpers.h"
#include "StarFallCharacter.h"
#include "StarFallThrusters.h"
#include "Materials/MaterialInstanceDynamic.h"
#include "Components/BoxComponent.h"
#include "Components/StaticMeshComponent.h"
#include "Components/PointLightComponent.h"
#include "Components/CapsuleComponent.h"
#include "Components/PoseableMeshComponent.h"
#include "GameFramework/SpringArmComponent.h"
#include "GameFramework/CharacterMovementComponent.h"
#include "Camera/CameraComponent.h"
#include "Engine/StaticMesh.h"
#include "Engine/World.h"
#include "EnhancedInputComponent.h"
#include "EnhancedInputSubsystems.h"
#include "InputMappingContext.h"
#include "InputAction.h"
#include "InputModifiers.h"
#include "Net/UnrealNetwork.h"
#include "UObject/ConstructorHelpers.h"

AStarFallBoard::AStarFallBoard()
{
	PrimaryActorTick.bCanEverTick = true;
	bReplicates = true;
	SetReplicateMovement(true);

	Body = CreateDefaultSubobject<UBoxComponent>(TEXT("Body"));
	RootComponent = Body;
	Body->SetBoxExtent(FVector(110.f, 35.f, 12.f));
	Body->SetCollisionProfileName(TEXT("Pawn"));

	Deck = CreateDefaultSubobject<UStaticMeshComponent>(TEXT("Deck"));
	Deck->SetupAttachment(Body);
	Deck->SetCollisionProfileName(TEXT("NoCollision"));
	static ConstructorHelpers::FObjectFinder<UStaticMesh> Model(TEXT("/Game/StarFall/Meshes/Board/Casco3/Casco3/StaticMeshes/Casco3.Casco3"));
	if (Model.Succeeded()) Deck->SetStaticMesh(Model.Object);

	SailPivot = CreateDefaultSubobject<USceneComponent>(TEXT("SailPivot"));
	SailPivot->SetupAttachment(Body);
	Sail = CreateDefaultSubobject<UStaticMeshComponent>(TEXT("Sail"));
	Sail->SetupAttachment(SailPivot);
	// The sheet should not affect movement or physics, but the chase camera must
	// detect it when it swings between the rider and the camera.
	Sail->SetCollisionEnabled(ECollisionEnabled::QueryOnly);
	Sail->SetCollisionObjectType(ECC_WorldDynamic);
	Sail->SetCollisionResponseToAllChannels(ECR_Ignore);
	Sail->SetCollisionResponseToChannel(ECC_Camera, ECR_Block);
	static ConstructorHelpers::FObjectFinder<UStaticMesh> SailModel(TEXT("/Game/StarFall/Meshes/Board/Vela3/Vela3/StaticMeshes/Vela3.Vela3"));
	if (SailModel.Succeeded()) Sail->SetStaticMesh(SailModel.Object);
	// a brass grip bar across the sail on the rider's side, held off it by two struts
	static ConstructorHelpers::FObjectFinder<UStaticMesh> Cyl(TEXT("/Engine/BasicShapes/Cylinder.Cylinder"));
	auto MakeBar = [this](const TCHAR* N) { UStaticMeshComponent* C = CreateDefaultSubobject<UStaticMeshComponent>(N); C->SetupAttachment(Sail); C->SetCollisionProfileName(TEXT("NoCollision")); return C; };
	GripBar = MakeBar(TEXT("GripBar")); GripStrutA = MakeBar(TEXT("GripStrutA")); GripStrutB = MakeBar(TEXT("GripStrutB"));
	// the grip bar is now part of SM_Prancha_Vela itself (Scripts/bake_grip_bar.py); these stay empty

	// the two stern jets of the sail board (mesh-space nozzle centres measured from the model)
	Thrusters = CreateDefaultSubobject<UStarFallThrusters>(TEXT("Thrusters"));
	Thrusters->SetupAttachment(Body);
	Thrusters->Nozzles = { FVector(95.f, -10.f, -3.f), FVector(95.f, 10.f, -3.f) };
	Thrusters->NozzleRadius = 7.f;
	Thrusters->ExhaustDir = FVector(1.f, 0.f, 0.f);
	Thrusters->NozzleRadius = 11.f;
	Thrusters->LightCandela = 40.f;

	Glow = CreateDefaultSubobject<UPointLightComponent>(TEXT("Glow"));
	Glow->SetupAttachment(Body);
	Glow->SetRelativeLocation(FVector(-60.f, 0.f, -30.f));
	Glow->SetIntensityUnits(ELightUnits::Candelas);
	Glow->SetIntensity(18.f);
	Glow->SetLightColor(FLinearColor(0.3f, 0.75f, 1.f));
	Glow->SetAttenuationRadius(500.f);
	Glow->SetCastShadows(false);

	CameraBoom = CreateDefaultSubobject<USpringArmComponent>(TEXT("CameraBoom"));
	CameraBoom->SetupAttachment(Body);
	CameraBoom->TargetArmLength = 680.f;
	CameraBoom->TargetOffset = FVector(0.f, 0.f, 125.f);
	CameraBoom->SocketOffset = FVector(0.f, 38.f, 32.f);   // over the shoulder, GTA-style chase view
	CameraBoom->SetRelativeRotation(FRotator(-10.f, -35.f, 0.f));
	CameraBoom->bInheritRoll = false;
	CameraBoom->bInheritPitch = false;
	CameraBoom->bEnableCameraLag = true;
	CameraBoom->CameraLagSpeed = 10.f;
	CameraBoom->bEnableCameraRotationLag = true;
	CameraBoom->CameraRotationLagSpeed = 9.f;

	Camera = CreateDefaultSubobject<UCameraComponent>(TEXT("Camera"));
	Camera->SetupAttachment(CameraBoom, USpringArmComponent::SocketName);
	Camera->FieldOfView = 86.f;
	DesiredCameraDistance = CameraBoom->TargetArmLength;
}

void AStarFallBoard::BeginPlay()
{
	Super::BeginPlay();
	DesiredCameraDistance = FMath::Clamp(CameraBoom->TargetArmLength, MinCameraDistance, MaxCameraDistance);
	FitDeck();
	Thrusters->Build(Deck);
	// the sail cloth drinks sunlight: animated energy flowing into its centre
	if (UMaterialInterface* M = LoadObject<UMaterialInterface>(nullptr, TEXT("/Game/StarFall/Materials/M_SolarSail3.M_SolarSail3")))
	{
		SailMat = UMaterialInstanceDynamic::Create(M, this);
		Sail->SetMaterial(0, SailMat);
	}
}

void AStarFallBoard::FitDeck()
{
	UStaticMesh* M = Deck->GetStaticMesh();
	if (!M) return;
	const FBoxSphereBounds B = M->GetBounds();
	// Casco2 (Meshy solar windsurf hull): 190 long along mesh X, nose at -X, deck top at mesh z 11.3,
	// mast socket at mesh (-20,0). Turned 180 so the nose leads; FitLength = real length in cm.
	const float S = FitLength / FMath::Max(1.f, 2.f * B.BoxExtent.X);
	const FRotator R(0.f, 180.f, 0.f);
	Deck->SetRelativeScale3D(FVector(S));
	Deck->SetRelativeRotation(R);
	const FVector O = R.RotateVector(FVector(0.f, 0.f, DeckTopZ) * S);
	Deck->SetRelativeLocation(-O);
	SailPivot->SetRelativeLocation(R.RotateVector(MastFoot * S) - O);
	// Vela3 (Pedro's sheet): mast pedestal at mesh (-57,0,-95), sail running to +X, 190 tall -> SailHeight cm
	SailK = SailHeight / 190.f;
	Sail->SetRelativeScale3D(FVector(SailK, SailK * SailMirror, SailK));
	Sail->SetRelativeRotation(FRotator(0.f, 180.f, 0.f));
	Sail->SetRelativeLocation(FVector(-57.f, 0.f, 95.f) * SailK);
	// grip bar in sail (mesh) space: along Y between the two hand holds, struts back to the sail cloth
	const float BarR = 1.6f, Y0 = HandBack.Y - 16.f, Y1 = HandFront.Y + 14.f;
	GripBar->SetRelativeLocation(FVector(HandFront.X, (Y0 + Y1) * 0.5f, HandFront.Z));
	GripBar->SetRelativeRotation(FRotator(0.f, 0.f, 90.f));
	GripBar->SetRelativeScale3D(FVector(BarR / 50.f, BarR / 50.f, (Y1 - Y0) / 100.f));
	for (int32 k = 0; k < 2; ++k)
	{
		UStaticMeshComponent* C = k ? GripStrutB : GripStrutA;
		C->SetRelativeLocation(FVector(HandFront.X * 0.5f + 4.f, k ? Y1 : Y0, HandFront.Z));
		C->SetRelativeRotation(FRotator(90.f, 0.f, 0.f));
		C->SetRelativeScale3D(FVector(BarR / 50.f, BarR / 50.f, (HandFront.X - 8.f) / 100.f));
	}
	if (UMaterialInterface* Mat = Deck->GetMaterial(0)) for (UStaticMeshComponent* C : { GripBar.Get(), GripStrutA.Get(), GripStrutB.Get() }) C->SetMaterial(0, Mat);
}

// Pedro's names first (Left_hand / Right_hand on the sail, Left_foot / Right_foot on the hull), then the old ones
static FName PickSocket(const UStaticMeshComponent* C, const TCHAR* A, const TCHAR* B)
{
	return C->DoesSocketExist(A) ? FName(A) : FName(B);
}
#define HandSockets_(i) PickSocket(Sail, (i) ? TEXT("Right_hand") : TEXT("Left_hand"), (i) ? TEXT("Mao_Dir") : TEXT("Mao_Esq"))
#define FootSockets_(i) PickSocket(Deck, (i) ? TEXT("Right_foot") : TEXT("Left_foot"), (i) ? TEXT("Pe_Dir") : TEXT("Pe_Esq"))

FVector AStarFallBoard::HandHold(int32 i) const
{
	if (bUseRigSockets && Sail->DoesSocketExist(HandSockets_(0)) && Sail->DoesSocketExist(HandSockets_(1)))
	{	// front hand on its socket, back hand a shoulder-width further along the boom toward the other socket
		const FVector A = Sail->GetSocketLocation(HandSockets_(0)), B = Sail->GetSocketLocation(HandSockets_(1));
		return (i & 1) ? A + (B - A).GetSafeNormal() * FMath::Min(HandSpan, (B - A).Size()) : A;
	}
	if (bUseRigSockets && Sail->DoesSocketExist(HandSockets_(i & 1))) return Sail->GetSocketLocation(HandSockets_(i & 1));
	return Sail->GetComponentTransform().TransformPosition(i == 0 ? HandFront : HandBack);
}

FVector AStarFallBoard::MastHandHold(int32 i) const
{
	// These board-local points are the neutral mast grips and are editable in the Board|Rider Pose panel.
	return GetActorTransform().TransformPosition((i & 1) ? GripBack : GripFront);
}

float AStarFallBoard::RiderSideSign() const
{
	const FVector L = GetActorTransform().InverseTransformPosition((MastHandHold(0) + MastHandHold(1)) * 0.5f);
	return L.Y >= 0.f ? 1.f : -1.f;
}

FVector AStarFallBoard::FootHold(int32 i) const
{
	if (bUseRigSockets && Deck->DoesSocketExist(FootSockets_(i & 1))) return Deck->GetSocketLocation(FootSockets_(i & 1));
	return GetActorTransform().TransformPosition(i == 0 ? FootFront : FootBack);
}

bool AStarFallBoard::HandSocketRot(int32 i, FQuat& Out) const
{
	if (!bUseRigSockets || !Sail->DoesSocketExist(HandSockets_(i & 1))) return false;
	Out = Sail->GetSocketQuaternion(HandSockets_(i & 1)); return true;
}

bool AStarFallBoard::FootSocketRot(int32 i, FQuat& Out) const
{
	if (!bUseRigSockets || !Deck->DoesSocketExist(FootSockets_(i & 1))) return false;
	Out = Deck->GetSocketQuaternion(FootSockets_(i & 1)); return true;
}

bool AStarFallBoard::Mount(AStarFallCharacter* Who)
{
	if (!HasAuthority() || !Who || Rider) return false;
	AController* C = Who->GetController();
	if (!C) return false;
	Rider = Who;
	Who->GetCharacterMovement()->DisableMovement();
	Who->SetActorEnableCollision(false);
	// standing on the deck, feet at the root
	Who->AttachToComponent(Body, FAttachmentTransformRules::SnapToTargetNotIncludingScale);
	// Anchor the capsule at the midpoint between the foot straps and face the sail.
	// Keep the root upright; the procedural spine pose supplies the counter-lean.
	const FRotator Stance(0.f, RiderYaw - 90.f * RiderSideSign(), 0.f);
	const float Half = Who->GetCapsuleComponent()->GetScaledCapsuleHalfHeight();
	const FVector Feet = GetActorTransform().InverseTransformPosition((FootHold(0) + FootHold(1)) * 0.5f);
	Who->SetActorRelativeLocation(Feet + Stance.RotateVector(FVector(0.f, 0.f, Half)));
	Who->SetActorRelativeRotation(Stance);
	C->Possess(this);
	Speed = 0.f;
	return true;
}

void AStarFallBoard::Dismount()
{
	if (!HasAuthority() || !Rider) return;
	AStarFallCharacter* Who = Rider;
	AController* C = GetController();
	Rider = nullptr;
	Who->DetachFromActor(FDetachmentTransformRules::KeepWorldTransform);
	Who->SetActorRotation(FRotator(0.f, GetActorRotation().Yaw, 0.f));
	Who->SetActorEnableCollision(true);
	Who->GetCharacterMovement()->SetMovementMode(MOVE_Falling);
	Who->GetCharacterMovement()->Velocity = GetActorForwardVector() * Speed * 0.3f;
	if (C) C->Possess(Who);
	Destroy();
}

void AStarFallBoard::BuildInput()
{
	if (Mapping) return;
	Mapping = NewObject<UInputMappingContext>(this, TEXT("SF_Board"));
	MoveAction = NewObject<UInputAction>(this, TEXT("SF_BMove")); MoveAction->ValueType = EInputActionValueType::Axis2D;
	SteerAction = NewObject<UInputAction>(this, TEXT("SF_BSteer")); SteerAction->ValueType = EInputActionValueType::Axis2D;
	GamepadLookAction = NewObject<UInputAction>(this, TEXT("SF_BGamepadLook")); GamepadLookAction->ValueType = EInputActionValueType::Axis2D;
	ZoomAction = NewObject<UInputAction>(this, TEXT("SF_BZoom")); ZoomAction->ValueType = EInputActionValueType::Axis1D;
	ClimbAction = NewObject<UInputAction>(this, TEXT("SF_BClimb")); ClimbAction->ValueType = EInputActionValueType::Axis1D;
	HopAction = NewObject<UInputAction>(this, TEXT("SF_BHop")); HopAction->ValueType = EInputActionValueType::Boolean;
	BoostAction = NewObject<UInputAction>(this, TEXT("SF_BBoost")); BoostAction->ValueType = EInputActionValueType::Boolean;
	LeaveAction = NewObject<UInputAction>(this, TEXT("SF_BLeave")); LeaveAction->ValueType = EInputActionValueType::Boolean;
	auto Sw = [this](FEnhancedActionKeyMapping& K) { auto* S = NewObject<UInputModifierSwizzleAxis>(this); S->Order = EInputAxisSwizzle::YXZ; K.Modifiers.Add(S); };
	auto Ng = [this](FEnhancedActionKeyMapping& K) { K.Modifiers.Add(NewObject<UInputModifierNegate>(this)); };
	{ auto& K = Mapping->MapKey(MoveAction, EKeys::W); Sw(K); }
	{ auto& K = Mapping->MapKey(MoveAction, EKeys::S); Sw(K); Ng(K); }
	Mapping->MapKey(MoveAction, EKeys::D);
	{ auto& K = Mapping->MapKey(MoveAction, EKeys::A); Ng(K); }
	Mapping->MapKey(MoveAction, EKeys::Gamepad_Left2D);
	Mapping->MapKey(SteerAction, EKeys::Mouse2D);
	Mapping->MapKey(GamepadLookAction, EKeys::Gamepad_Right2D);
	Mapping->MapKey(ZoomAction, EKeys::MouseWheelAxis);
	Mapping->MapKey(ClimbAction, EKeys::SpaceBar);
	{ auto& K = Mapping->MapKey(ClimbAction, EKeys::LeftControl); Ng(K); }
	Mapping->MapKey(ClimbAction, EKeys::Gamepad_RightTrigger);
	{ auto& K = Mapping->MapKey(ClimbAction, EKeys::Gamepad_LeftTrigger); Ng(K); }
	Mapping->MapKey(BoostAction, EKeys::LeftShift);
	Mapping->MapKey(LeaveAction, EKeys::B);
	{
		static const FKey Keys[4] = { EKeys::One, EKeys::Two, EKeys::Three, EKeys::Four };
		for (int32 k = 0; k < 4; ++k)
		{
			CamActions[k] = NewObject<UInputAction>(this, *FString::Printf(TEXT("SF_BCam%d"), k)); CamActions[k]->ValueType = EInputActionValueType::Boolean;
			Mapping->MapKey(CamActions[k], Keys[k]);
		}
	}
	Mapping->MapKey(LeaveAction, EKeys::Gamepad_FaceButton_Right);
}

void AStarFallBoard::PawnClientRestart()
{
	Super::PawnClientRestart();
	BuildInput();
	if (APlayerController* PC = Cast<APlayerController>(GetController()))
		if (auto* Sub = ULocalPlayer::GetSubsystem<UEnhancedInputLocalPlayerSubsystem>(PC->GetLocalPlayer()))
		{
			Sub->ClearAllMappings();
			Sub->AddMappingContext(Mapping, 0);
		}
}

void AStarFallBoard::SetupPlayerInputComponent(UInputComponent* PIC)
{
	Super::SetupPlayerInputComponent(PIC);
	BuildInput();
	if (auto* EI = Cast<UEnhancedInputComponent>(PIC))
	{
		EI->BindAction(MoveAction, ETriggerEvent::Triggered, this, &AStarFallBoard::OnMove);
		EI->BindAction(MoveAction, ETriggerEvent::Completed, this, &AStarFallBoard::OnMove);
		EI->BindAction(SteerAction, ETriggerEvent::Triggered, this, &AStarFallBoard::OnSteer);
		EI->BindAction(SteerAction, ETriggerEvent::Completed, this, &AStarFallBoard::OnSteer);
		EI->BindAction(GamepadLookAction, ETriggerEvent::Triggered, this, &AStarFallBoard::OnGamepadLook);
		EI->BindAction(GamepadLookAction, ETriggerEvent::Completed, this, &AStarFallBoard::OnGamepadLook);
		EI->BindAction(ZoomAction, ETriggerEvent::Triggered, this, &AStarFallBoard::OnZoom);
		EI->BindAction(ClimbAction, ETriggerEvent::Triggered, this, &AStarFallBoard::OnClimb);
		EI->BindAction(ClimbAction, ETriggerEvent::Completed, this, &AStarFallBoard::OnClimb);
		EI->BindAction(BoostAction, ETriggerEvent::Started, this, &AStarFallBoard::OnBoost);
		EI->BindAction(BoostAction, ETriggerEvent::Completed, this, &AStarFallBoard::OnBoost);
		EI->BindAction(LeaveAction, ETriggerEvent::Started, this, &AStarFallBoard::OnLeave);
		EI->BindAction(CamActions[0], ETriggerEvent::Started, this, &AStarFallBoard::OnCam1);
		EI->BindAction(CamActions[1], ETriggerEvent::Started, this, &AStarFallBoard::OnCam2);
		EI->BindAction(CamActions[2], ETriggerEvent::Started, this, &AStarFallBoard::OnCam3);
		EI->BindAction(CamActions[3], ETriggerEvent::Started, this, &AStarFallBoard::OnCam4);
	}
}

void AStarFallBoard::OnMove(const FInputActionValue& V) { MoveIn = V.Get<FVector2D>(); if (!HasAuthority()) ServerControls(MoveIn, ClimbIn, bBoost); }
void AStarFallBoard::OnSteer(const FInputActionValue& V)
{
	if (!IsLocallyControlled()) return;
	const FVector2D Look = V.Get<FVector2D>();
	// Mouse values are per-frame deltas.
	CameraYaw = FMath::UnwindDegrees(CameraYaw + Look.X * CameraLookSensitivity);
	CameraPitch = FMath::Clamp(CameraPitch + Look.Y * CameraLookSensitivity, -55.f, 35.f);
	CameraBoom->SetRelativeRotation(FRotator(CameraPitch, CameraYaw, 0.f));
}
void AStarFallBoard::OnGamepadLook(const FInputActionValue& V)
{
	if (!IsLocallyControlled()) return;
	const FVector2D Look = V.Get<FVector2D>();
	const float Scale = GamepadLookRate * GetWorld()->GetDeltaSeconds();
	CameraYaw = FMath::UnwindDegrees(CameraYaw + Look.X * Scale);
	CameraPitch = FMath::Clamp(CameraPitch + Look.Y * Scale, -55.f, 35.f);
	CameraBoom->SetRelativeRotation(FRotator(CameraPitch, CameraYaw, 0.f));
}
void AStarFallBoard::OnClimb(const FInputActionValue& V) { ClimbIn = FMath::Clamp(V.Get<float>(), -1.f, 1.f); if (!HasAuthority()) ServerControls(MoveIn, ClimbIn, bBoost); }
void AStarFallBoard::OnZoom(const FInputActionValue& V)
{
	if (!CameraBoom) return;
	// Scroll up zooms in (shorter arm), scroll down zooms out.
	const float Delta = V.Get<float>();
	DesiredCameraDistance = FMath::Clamp(DesiredCameraDistance - Delta * CameraZoomStep, MinCameraDistance, MaxCameraDistance);
}

void AStarFallBoard::UpdateCamera(float DeltaSeconds)
{
	if (!CameraBoom || !Camera) return;
	const bool bHasRider = Rider != nullptr;
	const float TargetFirstPersonBlend = bHasRider && DesiredCameraDistance <= FirstPersonDistance ? 1.f : 0.f;
	FirstPersonBlend = FMath::FInterpTo(FirstPersonBlend, TargetFirstPersonBlend, DeltaSeconds, 8.f);

	FVector EyeLocal = FVector::ZeroVector;
	if (Rider)
	{
		FVector EyeWorld = Rider->GetActorLocation() + Rider->GetActorUpVector() * 65.f;
		if (Rider->RidePose && Rider->RidePose->GetBoneIndex(TEXT("Head")) != INDEX_NONE)
			EyeWorld = Rider->RidePose->GetBoneLocationByName(TEXT("Head"), EBoneSpaces::WorldSpace);
		EyeWorld += GetActorForwardVector() * 12.f + GetActorUpVector() * 7.f;
		EyeLocal = GetActorTransform().InverseTransformPosition(EyeWorld);
	}

	CameraBoom->TargetArmLength = FMath::FInterpTo(CameraBoom->TargetArmLength,
		DesiredCameraDistance * (1.f - FirstPersonBlend), DeltaSeconds, CameraZoomInterpSpeed);
	CameraBoom->SetRelativeLocation(EyeLocal * FirstPersonBlend);
	CameraBoom->TargetOffset = FMath::Lerp(FVector(0.f, 0.f, 125.f), FVector::ZeroVector, FirstPersonBlend);
	CameraBoom->SocketOffset = FMath::Lerp(FVector(0.f, 38.f, 32.f), FVector::ZeroVector, FirstPersonBlend);
	CameraBoom->SetRelativeRotation(FRotator(CameraPitch, CameraYaw, 0.f));
	Camera->FieldOfView = FMath::Lerp(86.f, 92.f, FirstPersonBlend);

	if (IsLocallyControlled() && Rider && Rider->RidePose && bLocalFirstPersonHidden != (FirstPersonBlend >= 0.65f))
	{
		bLocalFirstPersonHidden = FirstPersonBlend >= 0.65f;
		Rider->RidePose->SetVisibility(!bLocalFirstPersonHidden);
	}
}
void AStarFallBoard::OnBoost(const FInputActionValue& V) { bBoost = V.Get<bool>(); if (!HasAuthority()) ServerControls(MoveIn, ClimbIn, bBoost); }
void AStarFallBoard::OnHop() { if (HasAuthority()) ServerHop_Implementation(); else ServerHop(); }
void AStarFallBoard::OnLeave() { if (HasAuthority()) Dismount(); else ServerLeave(); }

void AStarFallBoard::ServerControls_Implementation(FVector2D InMove, float InClimb, bool bInBoost)
{
	MoveIn = InMove.ClampAxes(-1.f, 1.f); ClimbIn = FMath::Clamp(InClimb, -1.f, 1.f); bBoost = bInBoost;
}
void AStarFallBoard::ServerHop_Implementation() { if (VerticalSpeed <= 1.f) VerticalSpeed = HopSpeed; }
void AStarFallBoard::ServerLeave_Implementation() { Dismount(); }

void AStarFallBoard::Tick(float Dt)
{
	Super::Tick(Dt);
	if (!bDebugHold) UpdateCamera(Dt);
	static const bool bPts = FParse::Param(FCommandLine::Get(), TEXT("sfgrippts"));
	if (bShowGripPoints || bPts)
	{
		const float Turn = FMath::Clamp(SailAngle / FMath::Max(1.f, MaxSailAngle), -1.f, 1.f);
		const float Blend = FMath::Clamp(Speed / FMath::Max(1.f, CruiseSpeed) * 1.5f + FMath::Abs(Turn) * 0.7f, 0.f, 1.f);
		const FVector H0 = MastHandHold(0);
		const FVector H1 = FMath::Lerp(MastHandHold(1), HandHold(1), Blend);
		DrawDebugSphere(GetWorld(), H0, 5.f, 10, FColor::Green, false, -1.f, SDPG_Foreground);
		DrawDebugSphere(GetWorld(), H1, 5.f, 10, FColor::Yellow, false, -1.f, SDPG_Foreground);
		DrawDebugSphere(GetWorld(), FootHold(0), 6.f, 10, FColor::Blue, false, -1.f, SDPG_Foreground);
		DrawDebugSphere(GetWorld(), FootHold(1), 6.f, 10, FColor::Cyan, false, -1.f, SDPG_Foreground);
	}
	Glow->SetIntensity(4.f);   // soft underglow of the levitation keel
	// every machine: sail swung to its trim, breathing in the wind (billow grows with speed)
	{
		const float T = GetWorld()->GetTimeSeconds();
		SailPivot->SetRelativeRotation(FRotator(0.f, -SailAngle + 2.5f * FMath::Sin(T * 1.7f), 0.f));
		const float Billow = 1.f + (0.10f + 0.25f * FMath::Clamp(Speed / BoostSpeed, 0.f, 1.f)) * (0.6f + 0.4f * FMath::Sin(T * 5.3f));
		const float S = Deck->GetRelativeScale3D().X;
		(void)Billow;   // the cloth now moves in the material (Wind)
		if (SailMat) SailMat->SetScalarParameterValue(TEXT("Wind"), 0.25f + 1.1f * FMath::Clamp(Speed / BoostSpeed, 0.f, 1.f));
		if (SailMat) SailMat->SetScalarParameterValue(TEXT("Energy"), 0.6f + 1.4f * FMath::Clamp(Speed / CruiseSpeed, 0.f, 1.5f));
	}
	Thrusters->SetPower(Rider ? 0.15f + FMath::Clamp(Speed / BoostSpeed, 0.f, 1.f) * 1.3f : 0.f);
	if (!HasAuthority() || !GetController()) return;

	// sail power: W fills the sail (cruise / Shift boost), S reefs it, nothing = slow loss of way
	const float Target = MoveIn.Y > 0.1f ? (bBoost ? BoostSpeed : CruiseSpeed) * MoveIn.Y : (MoveIn.Y < -0.1f ? 0.f : Speed * 0.985f);
	Speed = FMath::FInterpTo(Speed, Target, Dt, MoveIn.Y < -0.1f ? 2.5f : 1.0f);

	// A/D carve the board and bank into turns; the mouse orbits the chase camera, Space/Ctrl climb and dive.
	FRotator R = GetActorRotation();
	// the rider swings the sail to steer: its angle drives the turn
	const float YawIn = FMath::Clamp(MoveIn.X, -1.f, 1.f);
	SailAngle = FMath::FInterpTo(SailAngle, YawIn * MaxSailAngle, Dt, 3.f);
	R.Yaw += (SailAngle / MaxSailAngle) * TurnRate * Dt;
	const float PitchIn = FMath::Clamp(ClimbIn, -1.f, 1.f);
	R.Pitch = FMath::Clamp(R.Pitch + PitchIn * PitchRate * Dt, -40.f, 40.f);
	if (FMath::Abs(PitchIn) < 0.05f) R.Pitch = FMath::FInterpTo(R.Pitch, 0.f, Dt, 0.6f);   // levels out by itself
	Lean = FMath::FInterpTo(Lean, WindLean - (SailAngle / MaxSailAngle) * 30.f, Dt, 4.f);
	R.Roll = Lean;
	if (bDebugHold && (DebugTime += Dt) > 2.0f) ClimbIn = 0.f;

	// below stall speed the sail no longer holds it up: it sinks gently down to hover height
	const float Lift = FMath::Clamp(Speed / StallSpeed, 0.f, 1.f);
	VerticalSpeed = FMath::FInterpTo(VerticalSpeed, -400.f * (1.f - Lift), Dt, 2.f);

	const float WindPush = WindDriftSpeed + Speed * 0.025f;
	FVector Move = R.Vector() * Speed * Dt + FVector(0, 0, VerticalSpeed * Dt)
		- R.RotateVector(FVector::RightVector) * WindPush * Dt;

	// never below the surface: stay HoverHeight over the sea, the pier or the decks
	const FVector P = GetActorLocation();
	float Ground = -160.f;
	FHitResult H;
	FCollisionQueryParams Q(SCENE_QUERY_STAT(BoardHover), false, this);
	if (Rider) Q.AddIgnoredActor(Rider);
	if (GetWorld()->LineTraceSingleByChannel(H, P + FVector(0, 0, 50.f), P - FVector(0, 0, 5000.f), ECC_Visibility, Q))
		Ground = FMath::Max(Ground, H.ImpactPoint.Z);
	const float Floor = Ground + HoverHeight;
	if (P.Z + Move.Z < Floor)
	{
		Move.Z = FMath::FInterpTo(P.Z, Floor, Dt, 8.f) - P.Z;
		VerticalSpeed = 0.f;
		if (R.Pitch < 0.f) R.Pitch = FMath::FInterpTo(R.Pitch, 0.f, Dt, 4.f);   // skim, don't dig in
	}
	// ceiling: the sail loses the solar wind high up
	if (P.Z + Move.Z > 60000.f) Move.Z = FMath::Min(Move.Z, 0.f);
	SetActorRotation(R);

	FHitResult Hit;
	AddActorWorldOffset(Move, true, &Hit);
	if (Hit.bBlockingHit)
	{
		static double LastLog = 0; if (FPlatformTime::Seconds() - LastLog > 0.5) { LastLog = FPlatformTime::Seconds(); UE_LOG(LogTemp, Display, TEXT("SFShot: board hit %s / %s start-pen=%d"), *GetNameSafe(Hit.GetActor()), *GetNameSafe(Hit.GetComponent()), Hit.bStartPenetrating ? 1 : 0); }
		Speed *= 0.4f;
		AddActorWorldOffset(FVector::VectorPlaneProject(Move * (1.f - Hit.Time), Hit.Normal), true);
	}
}

void AStarFallBoard::GetLifetimeReplicatedProps(TArray<FLifetimeProperty>& OutLifetimeProps) const
{
	Super::GetLifetimeReplicatedProps(OutLifetimeProps);
	DOREPLIFETIME(AStarFallBoard, Rider);
	DOREPLIFETIME(AStarFallBoard, Speed);
	DOREPLIFETIME(AStarFallBoard, SailAngle);
}

void AStarFallBoard::SetCamView(int32 V)
{	// test views around the rider: behind (play view), front, left, right
	static const float Yaw[4] = { -35.f, 180.f, 90.f, -90.f };   // rear three-quarter view keeps the sail and rider visible
	const bool bPlay = V == 0;
	CameraYaw = Yaw[V & 3];
	CameraPitch = bPlay ? -10.f : -6.f;
	DesiredCameraDistance = bPlay ? 680.f : 520.f;
	CameraBoom->bEnableCameraLag = bPlay; CameraBoom->bEnableCameraRotationLag = bPlay;
}

void AStarFallBoard::DebugView()
{	// three-quarter side view so captures show the rider at the sail
	if (FParse::Param(FCommandLine::Get(), TEXT("sfhidesail"))) Sail->SetVisibility(false);   // rig inspection: see the rider, not the cloth
	float Cy = 145.f; FParse::Value(FCommandLine::Get(), TEXT("sfcamyaw="), Cy); CameraYaw = Cy; CameraPitch = -8.f;
	float Arm = 700.f, Sz = 120.f; FParse::Value(FCommandLine::Get(), TEXT("sfarm="), Arm); FParse::Value(FCommandLine::Get(), TEXT("sfsockz="), Sz);
	DesiredCameraDistance = CameraBoom->TargetArmLength = Arm;
	CameraBoom->SocketOffset = FVector(0.f, 0.f, Sz);
	CameraBoom->bDoCollisionTest = false;
	CameraBoom->bEnableCameraLag = false; CameraBoom->bEnableCameraRotationLag = false;   // the board is fast: lag would leave it off frame
	CameraBoom->SocketOffset = FVector::ZeroVector; CameraBoom->TargetOffset = FVector(0.f, 0.f, Sz);   // orbit the rider's chest
}
