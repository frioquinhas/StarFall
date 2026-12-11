#include "StarFallShip.h"
#include "StarFallCharacter.h"
#include "StarFallMissions.h"
#include "StarFallThrusters.h"
#include "Components/BoxComponent.h"
#include "Components/StaticMeshComponent.h"
#include "Components/CapsuleComponent.h"
#include "GameFramework/SpringArmComponent.h"
#include "GameFramework/CharacterMovementComponent.h"
#include "Camera/CameraComponent.h"
#include "Engine/StaticMesh.h"
#include "EnhancedInputComponent.h"
#include "EnhancedInputSubsystems.h"
#include "InputMappingContext.h"
#include "InputAction.h"
#include "InputModifiers.h"
#include "Net/UnrealNetwork.h"
#include "UObject/ConstructorHelpers.h"

AStarFallShip::AStarFallShip()
{
	PrimaryActorTick.bCanEverTick = true;
	bReplicates = true;
	SetReplicateMovement(true);
	bAlwaysRelevant = true;

	Body = CreateDefaultSubobject<UBoxComponent>(TEXT("Body"));
	RootComponent = Body;
	Body->SetCollisionProfileName(TEXT("Pawn"));
	Body->SetBoxExtent(FVector(1000.f, 300.f, 400.f));

	Hull = CreateDefaultSubobject<UStaticMeshComponent>(TEXT("Hull"));
	Hull->SetupAttachment(Body);
	Hull->SetCollisionProfileName(TEXT("NoCollision"));
	// Placeholder hull until the final ship models return.
	static ConstructorHelpers::FObjectFinder<UStaticMesh> Model(TEXT("/Engine/BasicShapes/Cube.Cube"));
	if (Model.Succeeded()) Hull->SetStaticMesh(Model.Object);
	// the galleon's two stern engine pods (mesh-space nozzle centres measured from the model)
	Thrusters = CreateDefaultSubobject<UStarFallThrusters>(TEXT("Thrusters"));
	Thrusters->SetupAttachment(Body);
	Thrusters->Nozzles = { FVector(-553.f, -1460.f, 370.f), FVector(553.f, -1460.f, 370.f) };
	Thrusters->NozzleRadius = 120.f;
	Thrusters->LightCandela = 900.f;

	CameraBoom = CreateDefaultSubobject<USpringArmComponent>(TEXT("CameraBoom"));
	CameraBoom->SetupAttachment(Body);
	CameraBoom->TargetArmLength = 9000.f;
	CameraBoom->SocketOffset = FVector(0.f, 0.f, 1800.f);
	CameraBoom->bUsePawnControlRotation = false;
	CameraBoom->bInheritRoll = false;
	CameraBoom->bEnableCameraLag = true;
	CameraBoom->CameraLagSpeed = 4.f;
	CameraBoom->bEnableCameraRotationLag = true;
	CameraBoom->CameraRotationLagSpeed = 3.f;
	CameraBoom->bDoCollisionTest = false;
	CameraBoom->SetRelativeRotation(FRotator(-8.f, 0.f, 0.f));

	Camera = CreateDefaultSubobject<UCameraComponent>(TEXT("Camera"));
	Camera->SetupAttachment(CameraBoom, USpringArmComponent::SocketName);
	Camera->FieldOfView = 80.f;
}

void AStarFallShip::BeginPlay()
{
	Super::BeginPlay();
	FitHull();
	Thrusters->Build(Hull);
}

void AStarFallShip::FitHull()
{
	UStaticMesh* M = Hull->GetStaticMesh();
	if (!M) return;
	const FBoxSphereBounds B = M->GetBounds();
	const float S = FitLength / FMath::Max(1.f, 2.f * B.BoxExtent.GetMax());
	Hull->SetRelativeScale3D(FVector(S));
	const FRotator R(0.f, HullYawOffset, 0.f);
	Hull->SetRelativeRotation(R);
	Hull->SetRelativeLocation(-R.RotateVector(B.Origin * S));   // centre the model on the root
	const FVector E = R.RotateVector(B.BoxExtent * S).GetAbs();
	Body->SetBoxExtent(E * FVector(0.9f, 0.6f, 0.7f));            // a little inside the silhouette (sails and bowsprit stick out)
	CameraBoom->TargetArmLength = FitLength * 1.35f;
	CameraBoom->SocketOffset = FVector(0.f, 0.f, E.Z * 1.1f);
}

bool AStarFallShip::Board(AStarFallCharacter* Who)
{
	if (!HasAuthority() || !Who || Pilot) return false;
	AController* C = Who->GetController();
	if (!C) return false;
	Pilot = Who;
	Who->SetActorHiddenInGame(true);
	Who->SetActorEnableCollision(false);
	Who->GetCharacterMovement()->DisableMovement();
	Who->AttachToComponent(Body, FAttachmentTransformRules::KeepWorldTransform);
	C->Possess(this);
	Throttle = 0.f; Speed = 0.f;
	if (AStarFallPlayerState* PS = C->GetPlayerState<AStarFallPlayerState>()) PS->Notify(TEXT("board:ship"));
	return true;
}

void AStarFallShip::Disembark()
{
	if (!HasAuthority() || !GetController()) return;
	AController* C = GetController();
	AStarFallCharacter* Who = Pilot;
	Pilot = nullptr;
	Who->DetachFromActor(FDetachmentTransformRules::KeepWorldTransform);
	// step off to the starboard side, on the deck level of whatever is there (pier or sea, the character falls onto it)
	const FVector Side = GetActorRightVector() * (Body->GetScaledBoxExtent().Y + 250.f);
	Who->SetActorLocation(GetActorLocation() + Side + FVector(0, 0, 200.f), false, nullptr, ETeleportType::TeleportPhysics);
	Who->SetActorRotation(FRotator(0.f, GetActorRotation().Yaw, 0.f));
	Who->SetActorHiddenInGame(false);
	Who->SetActorEnableCollision(true);
	Who->GetCharacterMovement()->SetMovementMode(MOVE_Falling);
	Throttle = 0.f; ThrottleInput = 0.f; Steer = FVector2D::ZeroVector; Climb = 0.f; bBoost = false;
	if (C) C->Possess(Who);
}

void AStarFallShip::BuildInput()
{
	if (Mapping) return;
	Mapping = NewObject<UInputMappingContext>(this, TEXT("SF_Helm"));
	ThrottleAction = NewObject<UInputAction>(this, TEXT("SF_Throttle")); ThrottleAction->ValueType = EInputActionValueType::Axis1D;
	SteerAction = NewObject<UInputAction>(this, TEXT("SF_Steer")); SteerAction->ValueType = EInputActionValueType::Axis2D;
	ClimbAction = NewObject<UInputAction>(this, TEXT("SF_Climb")); ClimbAction->ValueType = EInputActionValueType::Axis1D;
	BoostAction = NewObject<UInputAction>(this, TEXT("SF_Boost")); BoostAction->ValueType = EInputActionValueType::Boolean;
	LeaveAction = NewObject<UInputAction>(this, TEXT("SF_Leave")); LeaveAction->ValueType = EInputActionValueType::Boolean;

	auto Neg = [this](FEnhancedActionKeyMapping& K) { K.Modifiers.Add(NewObject<UInputModifierNegate>(this)); };
	Mapping->MapKey(ThrottleAction, EKeys::W);
	{ auto& K = Mapping->MapKey(ThrottleAction, EKeys::S); Neg(K); }
	Mapping->MapKey(ThrottleAction, EKeys::Gamepad_RightTriggerAxis);
	{ auto& K = Mapping->MapKey(ThrottleAction, EKeys::Gamepad_LeftTriggerAxis); Neg(K); }
	Mapping->MapKey(SteerAction, EKeys::D);
	{ auto& K = Mapping->MapKey(SteerAction, EKeys::A); Neg(K); }
	Mapping->MapKey(SteerAction, EKeys::Mouse2D);
	Mapping->MapKey(SteerAction, EKeys::Gamepad_Left2D);
	Mapping->MapKey(ClimbAction, EKeys::SpaceBar);
	{ auto& K = Mapping->MapKey(ClimbAction, EKeys::LeftControl); Neg(K); }
	Mapping->MapKey(BoostAction, EKeys::LeftShift);
	Mapping->MapKey(LeaveAction, EKeys::E);
	Mapping->MapKey(LeaveAction, EKeys::Gamepad_FaceButton_Top);
}

void AStarFallShip::PawnClientRestart()
{
	Super::PawnClientRestart();
	BuildInput();
	if (APlayerController* PC = Cast<APlayerController>(GetController()))
	{
		if (auto* Sub = ULocalPlayer::GetSubsystem<UEnhancedInputLocalPlayerSubsystem>(PC->GetLocalPlayer()))
		{
			Sub->ClearAllMappings();
			Sub->AddMappingContext(Mapping, 0);
		}
	}
}

void AStarFallShip::SetupPlayerInputComponent(UInputComponent* PlayerInputComponent)
{
	Super::SetupPlayerInputComponent(PlayerInputComponent);
	BuildInput();
	if (auto* EI = Cast<UEnhancedInputComponent>(PlayerInputComponent))
	{
		EI->BindAction(ThrottleAction, ETriggerEvent::Triggered, this, &AStarFallShip::OnThrottle);
		EI->BindAction(ThrottleAction, ETriggerEvent::Completed, this, &AStarFallShip::OnThrottle);
		EI->BindAction(SteerAction, ETriggerEvent::Triggered, this, &AStarFallShip::OnSteer);
		EI->BindAction(SteerAction, ETriggerEvent::Completed, this, &AStarFallShip::OnSteer);
		EI->BindAction(ClimbAction, ETriggerEvent::Triggered, this, &AStarFallShip::OnClimb);
		EI->BindAction(ClimbAction, ETriggerEvent::Completed, this, &AStarFallShip::OnClimb);
		EI->BindAction(BoostAction, ETriggerEvent::Started, this, &AStarFallShip::OnBoost);
		EI->BindAction(BoostAction, ETriggerEvent::Completed, this, &AStarFallShip::OnBoost);
		EI->BindAction(LeaveAction, ETriggerEvent::Started, this, &AStarFallShip::OnLeave);
	}
}

void AStarFallShip::OnThrottle(const FInputActionValue& V) { ThrottleInput = V.Get<float>(); SendControls(); }
void AStarFallShip::OnSteer(const FInputActionValue& V) { Steer = V.Get<FVector2D>().ClampAxes(-1.f, 1.f); SendControls(); }
void AStarFallShip::OnClimb(const FInputActionValue& V) { Climb = V.Get<float>(); SendControls(); }
void AStarFallShip::OnBoost(const FInputActionValue& V) { bBoost = V.Get<bool>(); SendControls(); }
void AStarFallShip::OnLeave() { if (HasAuthority()) Disembark(); else ServerLeave(); }

void AStarFallShip::SendControls()
{
	if (!HasAuthority()) ServerSetControls(ThrottleInput, Steer, Climb, bBoost);
}

void AStarFallShip::ServerSetControls_Implementation(float InThrottle, FVector2D InSteer, float InClimb, bool bInBoost)
{
	ThrottleInput = FMath::Clamp(InThrottle, -1.f, 1.f);
	Steer = InSteer.ClampAxes(-1.f, 1.f);
	Climb = FMath::Clamp(InClimb, -1.f, 1.f);
	bBoost = bInBoost;
}

void AStarFallShip::ServerLeave_Implementation() { Disembark(); }

void AStarFallShip::Tick(float Dt)
{
	Super::Tick(Dt);
	// exhaust on every machine: pilot flame when crewed, full burn with speed
	Thrusters->SetPower(Pilot ? 0.15f + 0.85f * FMath::Clamp(Speed / BoostSpeed, 0.f, 1.f) * 1.6f : 0.f);
	if (!HasAuthority() || !GetController()) return;

	if (bDebugHold) Steer = DebugSteer;
	// the throttle is a lever: holding W/S moves it, it stays where it was left
	Throttle = FMath::Clamp(Throttle + ThrottleInput * 0.6f * Dt, -0.3f, 1.f);
	const float Target = (bBoost && Throttle > 0.1f) ? BoostSpeed : Throttle * CruiseSpeed;
	Speed = FMath::FInterpConstantTo(Speed, Target, Dt, Acceleration * (bBoost ? 2.f : 1.f));

	FRotator R = GetActorRotation();
	R.Yaw += Steer.X * TurnRate * Dt;
	R.Pitch = FMath::Clamp(R.Pitch + Steer.Y * PitchRate * Dt, -35.f, 35.f);
	Bank = FMath::FInterpTo(Bank, -Steer.X * MaxBank, Dt, 2.f);
	R.Roll = Bank;
	SetActorRotation(R);
	// mouse steering is a rate: let it settle back when the mouse stops
	Steer *= FMath::Max(0.f, 1.f - 6.f * Dt);

	const FVector Move = (GetActorForwardVector() * Speed + FVector::UpVector * Climb * ClimbSpeed) * Dt;
	FHitResult Hit;
	AddActorWorldOffset(Move, true, &Hit);
	if (Hit.bBlockingHit)
	{	// scrape along whatever we hit and lose speed
		Speed *= 0.5f;
		AddActorWorldOffset(FVector::VectorPlaneProject(Move * (1.f - Hit.Time), Hit.Normal), true);
	}
}

void AStarFallShip::GetLifetimeReplicatedProps(TArray<FLifetimeProperty>& OutLifetimeProps) const
{
	Super::GetLifetimeReplicatedProps(OutLifetimeProps);
	DOREPLIFETIME(AStarFallShip, HullIntegrity);
	DOREPLIFETIME(AStarFallShip, Pilot);
	DOREPLIFETIME(AStarFallShip, Speed);
}
