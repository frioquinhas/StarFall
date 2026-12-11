#include "StarFallCharacter.h"
#include "Camera/CameraComponent.h"
#include "GameFramework/SpringArmComponent.h"
#include "GameFramework/CharacterMovementComponent.h"
#include "Components/CapsuleComponent.h"
#include "Components/SkeletalMeshComponent.h"
#include "Engine/SkeletalMesh.h"
#include "Animation/AnimSequence.h"
#include "EnhancedInputComponent.h"
#include "EnhancedInputSubsystems.h"
#include "InputMappingContext.h"
#include "InputAction.h"
#include "InputModifiers.h"
#include "UObject/ConstructorHelpers.h"
#include "StarFallShip.h"
#include "StarFallBoard.h"
#include "StarFallMissions.h"
#include "StarFallGameMode.h"
#include "Components/BoxComponent.h"
#include "EngineUtils.h"
#include "Components/PoseableMeshComponent.h"
#include "Components/StaticMeshComponent.h"
#include "Kismet/GameplayStatics.h"
#include "StarFallBlasterBolt.h"
#include "Engine/StaticMesh.h"

AStarFallCharacter::AStarFallCharacter()
{
	PrimaryActorTick.bCanEverTick = true;
	GetCapsuleComponent()->InitCapsuleSize(34.f, 92.f);

	static ConstructorHelpers::FObjectFinder<USkeletalMesh> Body(TEXT("/Game/StarFall/Meshes/UnityArt/Props/MESHY_Capitao2F/MESHY_Capitao2F.MESHY_Capitao2F"));
	// Each sequence is baked in the Captain's own bind pose and proportions.
	static ConstructorHelpers::FObjectFinder<UAnimSequence> Walk(TEXT("/Game/StarFall/Animations/Epic/Captain_Walk"));
	static ConstructorHelpers::FObjectFinder<UAnimSequence> Idle(TEXT("/Game/StarFall/Animations/Epic/Captain_Idle"));
	static ConstructorHelpers::FObjectFinder<UAnimSequence> Run(TEXT("/Game/StarFall/Animations/Epic/Captain_Run"));
	static ConstructorHelpers::FObjectFinder<UAnimSequence> CrouchedIdle(TEXT("/Game/StarFall/Animations/Epic/Captain_Crouch"));
	static ConstructorHelpers::FObjectFinder<UAnimSequence> CrouchedWalk(TEXT("/Game/StarFall/Animations/Epic/Captain_CrouchWalk"));
	static ConstructorHelpers::FObjectFinder<UAnimSequence> CrouchedBack(TEXT("/Game/StarFall/Animations/Epic/Captain_CrouchBack"));
	static ConstructorHelpers::FObjectFinder<UAnimSequence> CrouchedLeft(TEXT("/Game/StarFall/Animations/Epic/Captain_CrouchLeft"));
	static ConstructorHelpers::FObjectFinder<UAnimSequence> CrouchedRight(TEXT("/Game/StarFall/Animations/Epic/Captain_CrouchRight"));
	static ConstructorHelpers::FObjectFinder<UAnimSequence> Kneel(TEXT("/Game/StarFall/Animations/Epic/Captain_Kneel"));
	static ConstructorHelpers::FObjectFinder<UAnimSequence> Stand(TEXT("/Game/StarFall/Animations/Epic/Captain_Stand"));
	static ConstructorHelpers::FObjectFinder<UAnimSequence> Climb(TEXT("/Game/StarFall/Animations/Epic/Captain_Climb"));
	static ConstructorHelpers::FObjectFinder<UAnimSequence> Equip(TEXT("/Game/StarFall/Animations/Epic/Captain_Equip"));
	static ConstructorHelpers::FObjectFinder<UAnimSequence> PistolJog(TEXT("/Game/StarFall/Animations/Epic/Captain_PistolJog"));
	static ConstructorHelpers::FObjectFinder<UAnimSequence> Vault(TEXT("/Game/StarFall/Animations/Epic/Captain_Vault"));
	static ConstructorHelpers::FObjectFinder<UAnimSequence> Aim(TEXT("/Game/StarFall/Animations/Epic/Captain_Aim"));
	static ConstructorHelpers::FObjectFinder<UAnimSequence> AimWalk(TEXT("/Game/StarFall/Animations/Epic/Captain_AimWalk"));
	static ConstructorHelpers::FObjectFinder<UAnimSequence> AimBack(TEXT("/Game/StarFall/Animations/Epic/Captain_AimBack"));
	static ConstructorHelpers::FObjectFinder<UAnimSequence> AimLeft(TEXT("/Game/StarFall/Animations/Epic/Captain_AimLeft"));
	static ConstructorHelpers::FObjectFinder<UAnimSequence> AimRight(TEXT("/Game/StarFall/Animations/Epic/Captain_AimRight"));
	static ConstructorHelpers::FObjectFinder<UAnimSequence> Fire(TEXT("/Game/StarFall/Animations/Epic/Captain_Fire"));
	static ConstructorHelpers::FObjectFinder<UAnimSequence> Reload(TEXT("/Game/StarFall/Animations/Epic/Captain_Reload"));
	static ConstructorHelpers::FObjectFinder<UAnimSequence> Jump(TEXT("/Game/StarFall/Animations/Epic/Captain_Jump"));
	static ConstructorHelpers::FObjectFinder<UAnimSequence> Fall(TEXT("/Game/StarFall/Animations/Epic/Captain_Fall"));
	static ConstructorHelpers::FObjectFinder<UAnimSequence> Land(TEXT("/Game/StarFall/Animations/Epic/Captain_Land"));
	static ConstructorHelpers::FObjectFinder<UStaticMesh> Pistol(TEXT("/Game/StarFall/Weapons/EnergyPistol/EnergyPistol/StaticMeshes/EnergyPistol"));
	static ConstructorHelpers::FClassFinder<AStarFallBoard> BoardBPClass(TEXT("/Game/StarFall/Blueprints/BP_StarFallBoard"));
	if (BoardBPClass.Succeeded()) BoardClass = BoardBPClass.Class;
	else BoardClass = AStarFallBoard::StaticClass();
	if (Body.Succeeded()) GetMesh()->SetSkeletalMeshAsset(Body.Object);
	if (Walk.Succeeded()) MoveAnim = Walk.Object;
	if (Idle.Succeeded()) IdleAnim = Idle.Object;
	if (Run.Succeeded()) RunAnim = Run.Object;
	if (Jump.Succeeded()) JumpAnim = Jump.Object;
	FallAnim = Fall.Object;
	LandAnim = Land.Object;
	CrouchAnim = CrouchedIdle.Object;
	CrouchWalkAnim = CrouchedWalk.Object;
	CrouchBackAnim = CrouchedBack.Object;
	CrouchLeftAnim = CrouchedLeft.Object;
	CrouchRightAnim = CrouchedRight.Object;
	KneelAnim = Kneel.Object;
	StandAnim = Stand.Object;
	ClimbAnim = Climb.Object;
	EquipAnim = Equip.Object;
	PistolJogAnim = PistolJog.Object;
	VaultAnim = Vault.Object;
	AimAnim = Aim.Object;
	AimWalkAnim = AimWalk.Object;
	AimBackAnim = AimBack.Object;
	AimLeftAnim = AimLeft.Object;
	AimRightAnim = AimRight.Object;
	FireAnim = Fire.Object;
	ReloadAnim = Reload.Object;
	BlasterAsset = Pistol.Object;
	GetMesh()->SetAnimationMode(EAnimationMode::AnimationSingleNode);
	Blaster = CreateDefaultSubobject<UStaticMeshComponent>(TEXT("LaserBlaster"));
	Blaster->SetupAttachment(RootComponent);
	Blaster->SetCollisionEnabled(ECollisionEnabled::NoCollision);
	Blaster->SetCastShadow(false);
	Blaster->SetVisibility(false);

	bUseControllerRotationYaw = false;
	UCharacterMovementComponent* Move = GetCharacterMovement();
	Move->bOrientRotationToMovement = true;
	Move->RotationRate = FRotator(0.f, 540.f, 0.f);
	Move->MaxWalkSpeed = WalkSpeed;
	Move->JumpZVelocity = 520.f;
	Move->AirControl = 0.3f;
	Move->GetNavAgentPropertiesRef().bCanCrouch = true;
	Move->MaxWalkSpeedCrouched = CrouchSpeed;
	Move->SetCrouchedHalfHeight(58.f);

	RidePose = CreateDefaultSubobject<UPoseableMeshComponent>(TEXT("RidePose"));
	RidePose->SetupAttachment(GetCapsuleComponent());
	RidePose->AddTickPrerequisiteActor(this);
	RidePose->SetVisibility(false);
	RidePose->SetCollisionEnabled(ECollisionEnabled::NoCollision);
	GetMesh()->VisibilityBasedAnimTickOption = EVisibilityBasedAnimTickOption::AlwaysTickPoseAndRefreshBones;
	UpperBodySource = CreateDefaultSubobject<USkeletalMeshComponent>(TEXT("UpperBodyAnimation"));
	UpperBodySource->SetupAttachment(GetMesh());
	UpperBodySource->SetAnimationMode(EAnimationMode::AnimationSingleNode);
	UpperBodySource->SetVisibility(false);
	UpperBodySource->SetCastShadow(false);
	UpperBodySource->SetCollisionEnabled(ECollisionEnabled::NoCollision);
	UpperBodySource->VisibilityBasedAnimTickOption = EVisibilityBasedAnimTickOption::AlwaysTickPoseAndRefreshBones;
	UpperBodySource->SetComponentTickEnabled(false);

	CameraBoom = CreateDefaultSubobject<USpringArmComponent>(TEXT("CameraBoom"));
	CameraBoom->SetupAttachment(RootComponent);
	CameraBoom->TargetArmLength = 330.f;
	CameraBoom->SocketOffset = FVector(0.f, 55.f, 55.f);   // over the right shoulder
	CameraBoom->bUsePawnControlRotation = true;
	CameraBoom->bEnableCameraLag = true;
	CameraBoom->CameraLagSpeed = 12.f;
	CameraBoom->ProbeChannel = ECC_Camera;
	CameraBoom->ProbeSize = 18.f;
	CameraBoom->bDoCollisionTest = true;

	Camera = CreateDefaultSubobject<UCameraComponent>(TEXT("Camera"));
	Camera->SetupAttachment(CameraBoom, USpringArmComponent::SocketName);
	Camera->FieldOfView = 82.f;
}

void AStarFallCharacter::ApplyCharacterChoice(const FStarFallCharacterChoice& Choice)
{
	if (Choice.MeshPath.IsEmpty()) return;
	// Runtime load (LoadObject) instead of ConstructorHelpers: this is called after the menu, not in a constructor.
	if (USkeletalMesh* NewBody = LoadObject<USkeletalMesh>(nullptr, *Choice.MeshPath))
	{
		GetMesh()->SetSkeletalMeshAsset(NewBody);
		FitMesh();
	}
}

void AStarFallCharacter::BeginPlay()
{
	Super::BeginPlay();
	// Apply the character chosen in the pre-game menu (if any).
	if (AStarFallGameMode* GM = Cast<AStarFallGameMode>(GetWorld()->GetAuthGameMode()))
	{
		if (!GM->SelectedCharacter.MeshPath.IsEmpty())
		{
			ApplyCharacterChoice(GM->SelectedCharacter);
		}
	}
	FitMesh();
	Blaster->SetStaticMesh(BlasterAsset);
	GetCharacterMovement()->MaxWalkSpeed = WalkSpeed;
}

void AStarFallCharacter::FitMesh()
{
	USkeletalMeshComponent* M = GetMesh();
	USkeletalMesh* SM = M ? M->GetSkeletalMeshAsset() : nullptr;
	if (!SM) return;
	const FBoxSphereBounds B = SM->GetBounds();
	UpperBodySource->SetSkeletalMeshAsset(SM);
	UpperBodyBones.Reset();
	const FReferenceSkeleton& Ref = SM->GetRefSkeleton();
	const int32 Spine = Ref.FindBoneIndex(TEXT("Spine"));
	if (Spine != INDEX_NONE)
		for (int32 Bone = Spine; Bone < Ref.GetNum(); ++Bone)
			if (Bone == Spine || Ref.BoneIsChildOf(Bone, Spine))
				UpperBodyBones.Add(Bone);
	UpperClip = nullptr;
	const float H = FMath::Max(1.f, B.BoxExtent.Z * 2.f);
	const float S = BodyHeight / H;
	const float Bottom = (B.Origin.Z - B.BoxExtent.Z) * S;
	M->SetRelativeScale3D(FVector(S));
	M->SetRelativeLocationAndRotation(FVector(0.f, 0.f, -GetCapsuleComponent()->GetScaledCapsuleHalfHeight() - Bottom), FRotator(0.f, MeshYawOffset, 0.f));
	StandingMeshRelativeLocation = M->GetRelativeLocation();
	if (IdleAnim)
	{
		M->PlayAnimation(IdleAnim, true);
		M->SetPlayRate(1.f);
		M->SetPosition(0.f, false);
		CurrentAnim = IdleAnim;
	}
}

void AStarFallCharacter::BuildInput()
{
	if (Mapping) return;
	Mapping = NewObject<UInputMappingContext>(this, TEXT("SF_OnFoot"));
	MoveAction = NewObject<UInputAction>(this, TEXT("SF_Move")); MoveAction->ValueType = EInputActionValueType::Axis2D;
	LookAction = NewObject<UInputAction>(this, TEXT("SF_Look")); LookAction->ValueType = EInputActionValueType::Axis2D;
	ZoomAction = NewObject<UInputAction>(this, TEXT("SF_Zoom")); ZoomAction->ValueType = EInputActionValueType::Axis1D;
	JumpAction = NewObject<UInputAction>(this, TEXT("SF_Jump")); JumpAction->ValueType = EInputActionValueType::Boolean;
	RunAction = NewObject<UInputAction>(this, TEXT("SF_Run")); RunAction->ValueType = EInputActionValueType::Boolean;
	SlowWalkAction = NewObject<UInputAction>(this, TEXT("SF_SlowWalk")); SlowWalkAction->ValueType = EInputActionValueType::Boolean;
	AimAction = NewObject<UInputAction>(this, TEXT("SF_Aim")); AimAction->ValueType = EInputActionValueType::Boolean;
	FireAction = NewObject<UInputAction>(this, TEXT("SF_Fire")); FireAction->ValueType = EInputActionValueType::Boolean;
	ReloadAction = NewObject<UInputAction>(this, TEXT("SF_Reload")); ReloadAction->ValueType = EInputActionValueType::Boolean;
	EquipAction = NewObject<UInputAction>(this, TEXT("SF_Equip"));
	CrouchAction = NewObject<UInputAction>(this, TEXT("SF_Crouch")); CrouchAction->ValueType = EInputActionValueType::Boolean;
	InteractAction = NewObject<UInputAction>(this, TEXT("SF_Interact")); InteractAction->ValueType = EInputActionValueType::Boolean;
	BoardAction = NewObject<UInputAction>(this, TEXT("SF_CallBoard")); BoardAction->ValueType = EInputActionValueType::Boolean;

	auto Swizzle = [this](FEnhancedActionKeyMapping& Km)
	{
		UInputModifierSwizzleAxis* Sw = NewObject<UInputModifierSwizzleAxis>(this);
		Sw->Order = EInputAxisSwizzle::YXZ;
		Km.Modifiers.Add(Sw);
	};
	auto Negate = [this](FEnhancedActionKeyMapping& Km) { Km.Modifiers.Add(NewObject<UInputModifierNegate>(this)); };

	// WASD: W/S drive Y (forward), A/D drive X (right)
	{ FEnhancedActionKeyMapping& K = Mapping->MapKey(MoveAction, EKeys::W); Swizzle(K); }
	{ FEnhancedActionKeyMapping& K = Mapping->MapKey(MoveAction, EKeys::S); Swizzle(K); Negate(K); }
	{ Mapping->MapKey(MoveAction, EKeys::D); }
	{ FEnhancedActionKeyMapping& K = Mapping->MapKey(MoveAction, EKeys::A); Negate(K); }
	Mapping->MapKey(MoveAction, EKeys::Gamepad_Left2D);
	{ FEnhancedActionKeyMapping& K = Mapping->MapKey(LookAction, EKeys::Mouse2D); UInputModifierNegate* N = NewObject<UInputModifierNegate>(this); N->bX = false; N->bZ = false; K.Modifiers.Add(N); }
	{ FEnhancedActionKeyMapping& K = Mapping->MapKey(LookAction, EKeys::Gamepad_Right2D); UInputModifierNegate* N = NewObject<UInputModifierNegate>(this); N->bX = false; N->bZ = false; K.Modifiers.Add(N); }
	Mapping->MapKey(ZoomAction, EKeys::MouseWheelAxis);
	Mapping->MapKey(JumpAction, EKeys::SpaceBar);
	Mapping->MapKey(JumpAction, EKeys::Gamepad_FaceButton_Bottom);
	Mapping->MapKey(RunAction, EKeys::LeftShift);
	Mapping->MapKey(RunAction, EKeys::Gamepad_LeftThumbstick);
	Mapping->MapKey(AimAction, EKeys::RightMouseButton);
	Mapping->MapKey(AimAction, EKeys::Gamepad_LeftTrigger);
	Mapping->MapKey(FireAction, EKeys::LeftMouseButton);
	Mapping->MapKey(FireAction, EKeys::Gamepad_RightTrigger);
	Mapping->MapKey(ReloadAction, EKeys::R);
	Mapping->MapKey(EquipAction, EKeys::Q);
	Mapping->MapKey(EquipAction, EKeys::Gamepad_DPad_Right);
	Mapping->MapKey(CrouchAction, EKeys::LeftControl);
	Mapping->MapKey(CrouchAction, EKeys::Gamepad_RightThumbstick);
	// CapsLock / C toggles slow walk
	Mapping->MapKey(SlowWalkAction, EKeys::CapsLock);
	{ auto& K = Mapping->MapKey(SlowWalkAction, EKeys::C); Negate(K); }   // hold C for slow walk
	// Menu navigation (only works while the pre-game menu is open)
	Mapping->MapKey(MenuUpAction, EKeys::Up);
	Mapping->MapKey(MenuUpAction, EKeys::Gamepad_LeftStick_Up);
	Mapping->MapKey(MenuDownAction, EKeys::Down);
	Mapping->MapKey(MenuDownAction, EKeys::Gamepad_LeftStick_Down);
	Mapping->MapKey(MenuSelectAction, EKeys::Enter);
	Mapping->MapKey(MenuSelectAction, EKeys::Gamepad_FaceButton_Bottom);
	Mapping->MapKey(MenuBackAction, EKeys::Escape);
	Mapping->MapKey(MenuBackAction, EKeys::Gamepad_FaceButton_Right);
	Mapping->MapKey(InteractAction, EKeys::E);
	Mapping->MapKey(InteractAction, EKeys::Gamepad_FaceButton_Top);
	Mapping->MapKey(BoardAction, EKeys::B);
	Mapping->MapKey(BoardAction, EKeys::Gamepad_FaceButton_Right);
}

void AStarFallCharacter::PawnClientRestart()
{
	Super::PawnClientRestart();
	BuildInput();
	if (APlayerController* PC = Cast<APlayerController>(GetController()))
	{
		if (UEnhancedInputLocalPlayerSubsystem* Sub = ULocalPlayer::GetSubsystem<UEnhancedInputLocalPlayerSubsystem>(PC->GetLocalPlayer()))
		{
			Sub->ClearAllMappings();
			Sub->AddMappingContext(Mapping, 0);
		}
	}
}

void AStarFallCharacter::SetupPlayerInputComponent(UInputComponent* PlayerInputComponent)
{
	Super::SetupPlayerInputComponent(PlayerInputComponent);
	BuildInput();
	if (UEnhancedInputComponent* EI = Cast<UEnhancedInputComponent>(PlayerInputComponent))
	{
		EI->BindAction(MoveAction, ETriggerEvent::Triggered, this, &AStarFallCharacter::OnMove);
		EI->BindAction(LookAction, ETriggerEvent::Triggered, this, &AStarFallCharacter::OnLook);
		EI->BindAction(ZoomAction, ETriggerEvent::Triggered, this, &AStarFallCharacter::OnCameraZoom);
		EI->BindAction(JumpAction, ETriggerEvent::Started, this, &AStarFallCharacter::OnJumpPressed);
		EI->BindAction(JumpAction, ETriggerEvent::Completed, this, &ACharacter::StopJumping);
		EI->BindAction(RunAction, ETriggerEvent::Started, this, &AStarFallCharacter::OnRunStart);
		EI->BindAction(RunAction, ETriggerEvent::Completed, this, &AStarFallCharacter::OnRunStop);
		EI->BindAction(SlowWalkAction, ETriggerEvent::Started, this, &AStarFallCharacter::OnSlowWalkStart);
		EI->BindAction(SlowWalkAction, ETriggerEvent::Completed, this, &AStarFallCharacter::OnSlowWalkStop);
		EI->BindAction(AimAction, ETriggerEvent::Started, this, &AStarFallCharacter::OnAimStart);
		EI->BindAction(AimAction, ETriggerEvent::Completed, this, &AStarFallCharacter::OnAimStop);
		EI->BindAction(FireAction, ETriggerEvent::Started, this, &AStarFallCharacter::OnFireStart);
		EI->BindAction(FireAction, ETriggerEvent::Completed, this, &AStarFallCharacter::OnFireStop);
		EI->BindAction(ReloadAction, ETriggerEvent::Started, this, &AStarFallCharacter::OnReload);
		EI->BindAction(EquipAction, ETriggerEvent::Started, this, &AStarFallCharacter::ToggleBlaster);
		EI->BindAction(CrouchAction, ETriggerEvent::Started, this, &AStarFallCharacter::OnCrouchStart);
		EI->BindAction(CrouchAction, ETriggerEvent::Completed, this, &AStarFallCharacter::OnCrouchStop);
		EI->BindAction(MenuUpAction, ETriggerEvent::Started, this, &AStarFallCharacter::OnMenuUp);
		EI->BindAction(MenuDownAction, ETriggerEvent::Started, this, &AStarFallCharacter::OnMenuDown);
		EI->BindAction(MenuSelectAction, ETriggerEvent::Started, this, &AStarFallCharacter::OnMenuSelect);
		EI->BindAction(MenuBackAction, ETriggerEvent::Started, this, &AStarFallCharacter::OnMenuBack);
		EI->BindAction(InteractAction, ETriggerEvent::Started, this, &AStarFallCharacter::OnInteract);
		EI->BindAction(BoardAction, ETriggerEvent::Started, this, &AStarFallCharacter::OnBoard);
	}
}

void AStarFallCharacter::OnMenuUp()
{
	if (AStarFallGameMode* GM = Cast<AStarFallGameMode>(GetWorld()->GetAuthGameMode()))
		GM->MenuMove(-1);
}

void AStarFallCharacter::OnMenuDown()
{
	if (AStarFallGameMode* GM = Cast<AStarFallGameMode>(GetWorld()->GetAuthGameMode()))
		GM->MenuMove(1);
}

void AStarFallCharacter::OnMenuSelect()
{
	if (AStarFallGameMode* GM = Cast<AStarFallGameMode>(GetWorld()->GetAuthGameMode()))
		GM->MenuNextStep();
}

void AStarFallCharacter::OnMenuBack()
{
	if (AStarFallGameMode* GM = Cast<AStarFallGameMode>(GetWorld()->GetAuthGameMode()))
		GM->MenuPrevStep();
}

void AStarFallCharacter::OnMove(const FInputActionValue& V)
{
	const FVector2D In = V.Get<FVector2D>();
	if (!Controller) return;
	const FRotator Yaw(0.f, Controller->GetControlRotation().Yaw, 0.f);
	AddMovementInput(FRotationMatrix(Yaw).GetUnitAxis(EAxis::X), In.Y);
	AddMovementInput(FRotationMatrix(Yaw).GetUnitAxis(EAxis::Y), In.X);
}

void AStarFallCharacter::OnLook(const FInputActionValue& V)
{
	const FVector2D In = V.Get<FVector2D>();
	AddControllerYawInput(In.X);
	AddControllerPitchInput(In.Y);
}

void AStarFallCharacter::OnCameraZoom(const FInputActionValue& V)
{
	if (!CameraBoom) return;
	// Scroll up zooms in (shorter arm), scroll down zooms out.
	const float Delta = V.Get<float>();
	CameraZoomDistance = FMath::Clamp(CameraZoomDistance - Delta * CameraZoomStep, FMath::Max(0.f, MinCameraDistance), MaxCameraDistance);
}

void AStarFallCharacter::OnJumpPressed()
{
	if (bInParkour) return;
	if (bCrouching || IsCrouched()) SetCrouching(false);
	if (!StartParkour()) Jump();
}

void AStarFallCharacter::OnAimStart()
{
	if (bRidePoseOn || bInParkour) return;
	bAiming = true;
	if (bHolstering) { bHolstering = false; UpperActionEndTime = 0.f; }
	SetRunning(false);
	bUseControllerRotationYaw = true;
	GetCharacterMovement()->bOrientRotationToMovement = false;
}

void AStarFallCharacter::OnAimStop()
{
	bAiming = false;
	bUseControllerRotationYaw = false;
	GetCharacterMovement()->bOrientRotationToMovement = true;
}

void AStarFallCharacter::OnFireStart()
{
	bFireHeld = true;
	bShotRequested = true;
}

void AStarFallCharacter::OnFireStop() { bFireHeld = false; }

void AStarFallCharacter::ToggleBlaster()
{
	if (bRidePoseOn || bInParkour) return;
	const bool bHolster = bBlasterDrawn || bAiming || bFireHeld || bReloading;
	bBlasterDrawn = !bHolster;
	bHolstering = bHolster && EquipAnim;
	if (bHolster)
	{
		OnAimStop();
		bFireHeld = false;
		bShotRequested = false;
		bReloading = false;
		GetWorldTimerManager().ClearTimer(ReloadTimer);
		ActionEndTime = 0.f;
	}
	PlayUpperAction(EquipAnim, .52f, bHolster);
}

void AStarFallCharacter::OnReload()
{
	if (bReloading || CurrentAmmo >= MagazineSize || bInParkour || bRidePoseOn) return;
	if (!HasAuthority()) ServerReload();
	bReloading = true;
	bFireHeld = false;
	bHolstering = false;
	PlayUpperAction(ReloadAnim, 1.5f);
	GetWorldTimerManager().SetTimer(ReloadTimer, FTimerDelegate::CreateWeakLambda(this, [this]()
	{
		CurrentAmmo = MagazineSize;
		bReloading = false;
	}), 1.5f, false);
}

void AStarFallCharacter::ServerReload_Implementation()
{
	OnReload();
}

void AStarFallCharacter::OnCrouchStart() { SetCrouching(true); }
void AStarFallCharacter::OnCrouchStop() { SetCrouching(false); }

void AStarFallCharacter::SetCrouching(bool b)
{
	bCrouching = b;
	if (b) Crouch(); else UnCrouch();
	GetCharacterMovement()->MaxWalkSpeedCrouched = CrouchSpeed;
}

void AStarFallCharacter::PlayAction(UAnimSequence* Anim, float Duration)
{
	if (!Anim || !GetMesh() || bRidePoseOn) return;
	GetMesh()->PlayAnimation(Anim, false);
	GetMesh()->SetPlayRate(Anim->GetPlayLength() / FMath::Max(0.1f, Duration));
	CurrentAnim = Anim;
	bAnimLooping = false;
	bAnimPlaying = true;
	ActionEndTime = GetWorld()->GetTimeSeconds() + FMath::Max(0.1f, Duration);
}

void AStarFallCharacter::PlayUpperAction(UAnimSequence* Anim, float Duration, bool bReverse)
{
	if (!Anim || !UpperBodySource || bRidePoseOn) return;
	UpperBodySource->SetComponentTickEnabled(true);
	UpperBodySource->PlayAnimation(Anim, false);
	const float Length = Anim->GetPlayLength();
	// The first third of Epic's equip clip reaches an empty hand down to the belt.
	const float Start = Anim == EquipAnim ? Length / 3.f : 0.f;
	UpperBodySource->SetPosition(bReverse ? Length : Start, false);
	UpperBodySource->SetPlayRate((bReverse ? -1.f : 1.f) * (Length - Start) / Duration);
	UpperClip = Anim;
	UpperActionEndTime = GetWorld()->GetTimeSeconds() + Duration;
}

void AStarFallCharacter::ApplyUpperPose(bool bNeedAim)
{
	if (GetWorld()->GetTimeSeconds() >= UpperActionEndTime)
	{
		if (!bNeedAim || !AimAnim)
		{
			UpperBodySource->SetComponentTickEnabled(false);
			UpperClip = nullptr;
			return;
		}
		if (UpperClip != AimAnim)
		{
			UpperBodySource->SetComponentTickEnabled(true);
			UpperBodySource->PlayAnimation(AimAnim, true);
			UpperBodySource->SetPlayRate(1.f);
			UpperClip = AimAnim;
		}
	}
	if (!UpperClip) return;
	const TArray<FTransform>& Pose = UpperBodySource->GetBoneSpaceTransforms();
	if (Pose.Num() != RidePose->BoneSpaceTransforms.Num()) return;
	for (const int32 Bone : UpperBodyBones)
		RidePose->BoneSpaceTransforms[Bone] = Pose[Bone];
	RidePose->MarkRefreshTransformDirty();
}

UAnimSequence* AStarFallCharacter::SelectDirectionalClip(UAnimSequence* Front, UAnimSequence* Back, UAnimSequence* Left, UAnimSequence* Right) const
{
	const FVector Local = GetActorTransform().InverseTransformVectorNoScale(GetVelocity());
	UAnimSequence* Clip = FMath::Abs(Local.Y) > FMath::Abs(Local.X)
		? (Local.Y > 0.f ? Right : Left) : (Local.X < 0.f ? Back : Front);
	return Clip ? Clip : Front;
}

bool AStarFallCharacter::StartParkour()
{
	if (bInParkour || bRidePoseOn || bReloading || GetCharacterMovement()->IsFalling() || !GetWorld()) return false;
	const FVector Forward = Controller ? FRotationMatrix(FRotator(0.f, Controller->GetControlRotation().Yaw, 0.f)).GetUnitAxis(EAxis::X) : GetActorForwardVector();
	const float HalfHeight = GetCapsuleComponent()->GetScaledCapsuleHalfHeight();
	const float Radius = GetCapsuleComponent()->GetScaledCapsuleRadius();
	const FVector FloorPoint = GetActorLocation() - FVector(0.f, 0.f, HalfHeight);
	const FVector Chest = FloorPoint + FVector(0.f, 0.f, 30.f);
	FCollisionQueryParams Params(SCENE_QUERY_STAT(StarFallParkour), false, this);
	FHitResult WallHit;
	if (!GetWorld()->LineTraceSingleByChannel(WallHit, Chest, Chest + Forward * (Radius + 65.f), ECC_Visibility, Params) || !WallHit.bBlockingHit)
		return false;

	// Probe the top just past the front face before checking space for the capsule.
	const FVector TopProbe = WallHit.ImpactPoint + Forward * 24.f;
	FHitResult TopHit;
	const FVector TopStart = TopProbe + FVector(0.f, 0.f, MaxClimbHeight + 100.f);
	const FVector TopEnd = FVector(TopProbe.X, TopProbe.Y, FloorPoint.Z + 10.f);
	if (!GetWorld()->LineTraceSingleByChannel(TopHit, TopStart, TopEnd, ECC_Visibility, Params) || !TopHit.bBlockingHit)
		return false;
	const float ObstacleHeight = TopHit.ImpactPoint.Z - FloorPoint.Z;
	if (ObstacleHeight < 28.f || ObstacleHeight > MaxClimbHeight || !GetCharacterMovement()->IsWalkable(TopHit)) return false;

	FVector Landing = TopHit.ImpactPoint + Forward * (Radius + 205.f);
	const FVector IntoWall = (-WallHit.ImpactNormal).GetSafeNormal2D();
	const bool bHighWall = ObstacleHeight > MaxVaultHeight;
	if (bHighWall)
	{
		// Land on the ledge. A narrow wall must have space for the capsule at its centre.
		const FVector TopCentre = WallHit.ImpactPoint + IntoWall * (Radius + 2.f);
		FHitResult Support;
		const FVector Probe(TopCentre.X, TopCentre.Y, TopHit.ImpactPoint.Z);
		if (!GetWorld()->LineTraceSingleByChannel(Support, Probe + FVector::UpVector * 8.f,
			Probe - FVector::UpVector * 8.f, ECC_Visibility, Params) || !GetCharacterMovement()->IsWalkable(Support))
			return false;
		Landing = Support.ImpactPoint;
	}
	const float StandingHeight = GetClass()->GetDefaultObject<ACharacter>()->GetCapsuleComponent()->GetScaledCapsuleHalfHeight();
	Landing.Z += StandingHeight + .5f * (UCharacterMovementComponent::MIN_FLOOR_DIST + UCharacterMovementComponent::MAX_FLOOR_DIST);
	const FCollisionShape CapsuleShape = FCollisionShape::MakeCapsule(Radius, StandingHeight);
	if (GetWorld()->OverlapBlockingTestByChannel(Landing, GetActorQuat(), ECC_Pawn, CapsuleShape, Params))
		return false;

	SetCrouching(false);
	bInParkour = true;
	bClimbingWall = bHighWall;
	WallEdge = FVector(WallHit.ImpactPoint.X, WallHit.ImpactPoint.Y, TopHit.ImpactPoint.Z);
	WallForward = IntoWall;
	if (bClimbingWall)
	{
		bUseControllerRotationYaw = false;
		SetActorRotation(WallForward.Rotation());
	}
	UpperActionEndTime = 0.f;
	bHolstering = false;
	ParkourStartLocation = GetActorLocation();
	ParkourEndLocation = Landing;
	ParkourStartTime = GetWorld()->GetTimeSeconds();
	ParkourDuration = bClimbingWall ? 1.5f : 0.62f;
	GetCharacterMovement()->DisableMovement();
	GetCapsuleComponent()->SetCollisionEnabled(ECollisionEnabled::NoCollision);
	UAnimSequence* TraversalAnim = ObstacleHeight > MaxVaultHeight ? ClimbAnim : VaultAnim;
	if (!TraversalAnim) TraversalAnim = JumpAnim ? JumpAnim : RunAnim;
	PlayAction(TraversalAnim, ParkourDuration);
	return true;
}

void AStarFallCharacter::AdvanceParkour()
{
	const float Phase = FMath::Clamp((GetWorld()->GetTimeSeconds() - ParkourStartTime) / ParkourDuration, 0.f, 1.f);
	FVector Position;
	if (bClimbingWall)
	{
		// The capsule stays against the front face during the catch. It moves onto
		// the top as the leading knee comes over and the hands release.
		const FVector Hang = WallEdge - WallForward * 44.f - FVector::UpVector * 77.f;
		const FVector Pull = WallEdge - WallForward * 41.f - FVector::UpVector * 31.f;
		const FVector Lift = WallEdge - WallForward * 33.f + FVector::UpVector * 46.f;
		const FVector Plant = WallEdge - WallForward * 10.f + FVector::UpVector * 84.f;
		const FVector Step = ParkourEndLocation - WallForward * 20.f;
		auto Segment = [Phase](const FVector& From, const FVector& To, float Start, float End)
		{
			return FMath::Lerp(From, To, FMath::SmoothStep(Start, End, Phase));
		};
		if (Phase < .24f) Position = Segment(ParkourStartLocation, Hang, 0.f, .24f);
		else if (Phase < .44f) Position = Segment(Hang, Pull, .24f, .44f);
		else if (Phase < .60f) Position = Segment(Pull, Lift, .44f, .60f);
		else if (Phase < .76f) Position = Segment(Lift, Plant, .60f, .76f);
		else if (Phase < .89f) Position = Segment(Plant, Step, .76f, .89f);
		else Position = Segment(Step, ParkourEndLocation, .89f, 1.f);
	}
	else
	{
		Position = FMath::Lerp(ParkourStartLocation, ParkourEndLocation, Phase);
		Position.Z += FMath::Sin(Phase * PI) * 70.f;
	}
	SetActorLocation(Position, false);
	if (Phase >= 1.f)
	{
		bInParkour = false;
		if (bClimbingWall) bUseControllerRotationYaw = bAiming;
		bClimbingWall = false;
		GetCapsuleComponent()->SetCollisionEnabled(ECollisionEnabled::QueryAndPhysics);
		GetCharacterMovement()->SetMovementMode(MOVE_Walking);
	}
}

void AStarFallCharacter::FireLaser()
{
	if (bReloading || bInParkour || bRidePoseOn || CurrentAmmo <= 0 || !GetWorld() || !Blaster->IsVisible()) return;
	const float Now = GetWorld()->GetTimeSeconds();
	if (Now < NextShotTime) return;
	NextShotTime = Now + 0.16f;
	bHolstering = false;
	PlayUpperAction(FireAnim, 0.22f);
	FVector Eyes;
	FRotator View;
	Eyes = Camera->GetComponentLocation();
	View = Camera->GetComponentRotation();
	FHitResult SightHit;
	FCollisionQueryParams Params(SCENE_QUERY_STAT(StarFallCrosshair), true, this);
	const FVector SightEnd = Eyes + View.Vector() * 12000.f;
	const bool bSightHit = GetWorld()->LineTraceSingleByChannel(SightHit, Eyes, SightEnd, ECC_Visibility, Params);
	const FVector Muzzle = Blaster->GetSocketLocation(TEXT("Muzzle"));
	const FVector Target = bSightHit ? SightHit.ImpactPoint : SightEnd;
	const FVector Direction = FVector::DotProduct(Target - Muzzle, View.Vector()) > 0.f
		? (Target - Muzzle).GetSafeNormal() : View.Vector();
	if (!HasAuthority()) --CurrentAmmo;
	ServerFire(Muzzle, Direction);
}

void AStarFallCharacter::ServerFire_Implementation(FVector_NetQuantize Muzzle, FVector_NetQuantizeNormal SightDirection)
{
	if (!GetWorld() || !Controller || CurrentAmmo <= 0 || bReloading || bInParkour || bRidePoseOn) return;
	const float Now = GetWorld()->GetTimeSeconds();
	if (Now < LastServerShotTime) return;
	if (FVector::DistSquared(Muzzle, GetActorLocation()) > FMath::Square(155.f) || SightDirection.IsNearlyZero()) return;
	LastServerShotTime = Now + 0.14f;
	--CurrentAmmo;
	const FVector Start = Muzzle;
	const FVector Direction = SightDirection.GetSafeNormal();
	const FVector End = Start + Direction * 12000.f;
	FCollisionQueryParams Params(SCENE_QUERY_STAT(StarFallLaser), true, this);
	Params.AddIgnoredActor(this);
	FHitResult Hit;
	FVector BeamEnd = End;
	const FVector UpperBody = GetActorLocation() + FVector::UpVector * (IsCrouched() ? CrouchedEyeHeight : BaseEyeHeight);
	const bool bMuzzleInsideCover = GetWorld()->LineTraceSingleByChannel(Hit, UpperBody, Start, ECC_Visibility, Params);
	if (bMuzzleInsideCover || GetWorld()->LineTraceSingleByChannel(Hit, Start, End, ECC_Visibility, Params))
	{
		BeamEnd = Hit.ImpactPoint;
		if (AActor* Target = Hit.GetActor())
			UGameplayStatics::ApplyPointDamage(Target, 25.f, Direction, Hit, Controller, this, nullptr);
	}
	MulticastLaser(Start, BeamEnd, Hit.bBlockingHit);
}

void AStarFallCharacter::MulticastLaser_Implementation(FVector_NetQuantize Start, FVector_NetQuantize End, bool bHit)
{
	if (GetNetMode() == NM_DedicatedServer) return;
	if (auto* Bolt = GetWorld()->SpawnActor<AStarFallBlasterBolt>(Start, FRotator::ZeroRotator))
		Bolt->Launch(End, bHit);
}

void AStarFallCharacter::SetRunning(bool b)
{
	if (bCrouching) b = false;
	GetCharacterMovement()->MaxWalkSpeed = bCrouching ? CrouchSpeed : (b ? RunSpeed : (bSlowWalk ? SlowWalkSpeed : WalkSpeed));
	if (!HasAuthority()) ServerSetRunning(b);
}

void AStarFallCharacter::ServerSetRunning_Implementation(bool b)
{
	GetCharacterMovement()->MaxWalkSpeed = bCrouching ? CrouchSpeed : (b ? RunSpeed : (bSlowWalk ? SlowWalkSpeed : WalkSpeed));
}

void AStarFallCharacter::SetSlowWalk(bool b)
{
	bSlowWalk = b;
	GetCharacterMovement()->MaxWalkSpeed = bCrouching ? CrouchSpeed : (bSlowWalk ? SlowWalkSpeed : WalkSpeed);
	if (!HasAuthority()) ServerSetSlowWalk(b);
}

void AStarFallCharacter::ServerSetSlowWalk_Implementation(bool b)
{
	bSlowWalk = b;
	GetCharacterMovement()->MaxWalkSpeed = bCrouching ? CrouchSpeed : (bSlowWalk ? SlowWalkSpeed : WalkSpeed);
}

void AStarFallCharacter::Tick(float DeltaSeconds)
{
	Super::Tick(DeltaSeconds);
	if (bInParkour) AdvanceParkour();
	if (!GetAttachParentActor()) AlignFeetToFloor();
	// attachment replicates, so every machine knows when the captain stands on a sail board
	UpdateRidePose(Cast<AStarFallBoard>(GetAttachParentActor()) != nullptr);
	if (!bRidePoseOn && !bInParkour && bWasCrouched != IsCrouched())
	{
		bWasCrouched = IsCrouched();
		if (!GetCharacterMovement()->IsFalling())
		{
			PlayAction(bWasCrouched ? KneelAnim : StandAnim, bWasCrouched ? .32f : .38f);
			// The capsule has already changed height. Sample the planted feet before
			// copying the pose for the blaster, even when transitioning from a sprint.
			GetMesh()->TickAnimation(0.f, false);
			GetMesh()->RefreshBoneTransforms();
		}
	}
	if (!bRidePoseOn) UpdateAimPose(bAiming);
	if (!bPitchApplied && IsLocallyControlled() && Controller)
	{	// start with a slight downward angle for the third-person gameplay view
		FRotator R = Controller->GetControlRotation(); R.Pitch = InitialPitch; Controller->SetControlRotation(R);
		bPitchApplied = true;
	}
	if (IsLocallyControlled() && Camera && CameraBoom)
	{
		const float NormalZoom = bAiming ? FMath::Min(AimCameraDistance, CameraZoomDistance) : CameraZoomDistance;
		const FRotator ViewRot = Controller ? Controller->GetControlRotation() : GetActorRotation();
		const FVector ThirdPersonOffset(0.f, bAiming ? 68.f : 55.f, 0.f);
		CameraBoom->TargetOffset = FVector::UpVector * (IsCrouched() ? CrouchedEyeHeight : BaseEyeHeight);
		const FVector CameraOrigin = CameraBoom->GetComponentLocation() + CameraBoom->TargetOffset;
		const FVector DesiredCamera = CameraOrigin - ViewRot.Vector() * NormalZoom + ViewRot.RotateVector(ThirdPersonOffset);
		FCollisionQueryParams CameraParams(SCENE_QUERY_STAT(StarFallCamera), true, this);
		FHitResult CameraHit;
		const bool bCameraPathBlocked = NormalZoom > KINDA_SMALL_NUMBER && GetWorld()->SweepSingleByChannel(
			CameraHit, CameraOrigin, DesiredCamera, FQuat::Identity, ECC_Camera,
			FCollisionShape::MakeSphere(CameraBoom->ProbeSize), CameraParams);
		// Keep the camera on the player's side of any wall/prop between the pivot and
		// the ideal over-the-shoulder position. The spring arm repeats this test on
		// its socket, while this safe length also covers the custom shoulder offset.
		const float SafeFraction = bCameraPathBlocked
			? FMath::Clamp((CameraHit.Distance - CameraCollisionPadding) / FMath::Max(1., FVector::Dist(CameraOrigin, DesiredCamera)), 0., 1.)
			: 1.f;
		const float SafeArmDistance = NormalZoom * SafeFraction;
		const bool bCameraBlockedNearPlayer = bCameraPathBlocked && SafeArmDistance <= FirstPersonThreshold;
		const bool bFirstPerson = CameraZoomDistance <= FirstPersonThreshold || bCameraBlockedNearPlayer;
		CameraOffsetTarget = bFirstPerson ? FVector::ZeroVector : ThirdPersonOffset * SafeFraction;
		const float ArmTarget = bFirstPerson ? 0.f : SafeArmDistance;
		CameraArmCurrent = bCameraPathBlocked || bFirstPerson ? ArmTarget : FMath::FInterpTo(CameraArmCurrent, ArmTarget, DeltaSeconds, 10.f);
		CameraOffsetCurrent = bCameraPathBlocked || bFirstPerson ? CameraOffsetTarget : FMath::VInterpTo(CameraOffsetCurrent, CameraOffsetTarget, DeltaSeconds, 10.f);
		CameraBoom->bEnableCameraLag = !bFirstPerson && !bCameraPathBlocked;
		CameraFovTarget = bFirstPerson ? 90.f : (bAiming ? 68.f : 82.f);
		CameraFovCurrent = FMath::FInterpTo(CameraFovCurrent, CameraFovTarget, DeltaSeconds, 8.f);
		CameraBoom->TargetArmLength = CameraArmCurrent;
		CameraBoom->SocketOffset = CameraOffsetCurrent;
		Camera->SetFieldOfView(CameraFovCurrent);
		GetMesh()->SetOwnerNoSee(bFirstPerson && !bAimPoseOn);
		RidePose->SetOwnerNoSee(bFirstPerson && bAimPoseOn);
		if (Blaster) Blaster->SetOwnerNoSee(false);
		bWasFirstPerson = bFirstPerson;
	}
	if ((bAiming || bFireHeld) && Controller && !bInParkour)
	{
		FRotator Facing(0.f, Controller->GetControlRotation().Yaw, 0.f);
		SetActorRotation(FMath::RInterpTo(GetActorRotation(), Facing, DeltaSeconds, 12.f));
	}
	if ((bFireHeld || bShotRequested) && IsLocallyControlled())
	{
		FireLaser();
		bShotRequested = false;
	}
	// Locomotion state machine: idle, walk, crouch, run, aim, jump and obstacle traversal.
	USkeletalMeshComponent* M = GetMesh();
	if (!M) return;
	const float Speed = GetVelocity().Size2D();
	const bool bMoving = Speed > 20.f && !GetCharacterMovement()->IsFalling();
	const bool bRunning = bMoving && GetCharacterMovement()->MaxWalkSpeed > WalkSpeed + 10.f;
	const bool bFalling = GetCharacterMovement()->IsFalling();
	// The board ride has its own pose. Do not keep advancing the on-foot idle clip
	// underneath the poseable mesh or it will make the rider sway and twist.
	if (bRidePoseOn || bInParkour) return;
	const float Now = GetWorld()->GetTimeSeconds();
	if (bFalling && (CurrentAnim == KneelAnim || CurrentAnim == StandAnim))
		ActionEndTime = 0.f;
	if (bAnimPlaying && !bAnimLooping && Now < ActionEndTime)
		return;
	if (!bFalling && CurrentAnim && (CurrentAnim == JumpAnim || CurrentAnim == FallAnim) && LandAnim && !bInParkour)
	{
		PlayAction(LandAnim, .22f);
		return;
	}

	UAnimSequence* TargetAnim = nullptr;
	float TargetRate = 1.f;
	if (bFalling)
	{
		TargetAnim = GetVelocity().Z <= 0.f && FallAnim ? FallAnim : JumpAnim;
		if (TargetAnim && TargetAnim == JumpAnim)
		{
			const float RiseTime = GetCharacterMovement()->JumpZVelocity / FMath::Max(1.f, -GetCharacterMovement()->GetGravityZ());
			TargetRate = JumpAnim->GetPlayLength() / FMath::Max(.1f, RiseTime);
		}
	}
	else if (IsCrouched() && CrouchAnim)
	{
		TargetAnim = bMoving && CrouchWalkAnim
			? SelectDirectionalClip(CrouchWalkAnim, CrouchBackAnim, CrouchLeftAnim, CrouchRightAnim) : CrouchAnim.Get();
		if (bMoving) TargetRate = FMath::Clamp(Speed / CrouchSpeed, 0.6f, 1.7f);
	}
	else if (bRunning && bBlasterDrawn && !bAiming && PistolJogAnim)
	{
		TargetAnim = PistolJogAnim;
		TargetRate = FMath::Clamp(Speed / RunSpeed, 0.6f, 1.8f);
	}
	else if ((bAiming || bBlasterDrawn) && AimAnim)
	{
		TargetAnim = AimAnim;
		if (bMoving && AimWalkAnim)
		{
			TargetAnim = SelectDirectionalClip(AimWalkAnim, AimBackAnim, AimLeftAnim, AimRightAnim);
			TargetRate = FMath::Clamp(Speed / WalkSpeed, 0.6f, 2.f);
		}
	}
	else if (bRunning && !bAiming && RunAnim)
	{
		TargetAnim = RunAnim;
		TargetRate = FMath::Clamp(Speed / RunSpeed, 0.6f, 2.2f);
	}
	else if (bMoving && MoveAnim)
	{
		TargetAnim = MoveAnim;
		TargetRate = FMath::Clamp(Speed / (bSlowWalk ? SlowWalkSpeed : WalkSpeed), 0.6f, 2.2f);
	}
	else if (IdleAnim)
	{
		TargetAnim = IdleAnim;
		TargetRate = 1.f;
	}

	const bool bLoop = !bFalling || (FallAnim && TargetAnim == FallAnim);
	if (TargetAnim && (TargetAnim != CurrentAnim.Get() || bLoop != bAnimLooping))
	{
		M->PlayAnimation(TargetAnim, bLoop);   // loop on ground, play once in air
		CurrentAnim = TargetAnim;
		bAnimLooping = bLoop;
		bAnimPlaying = true;
	}
	if (TargetAnim)
	{
		M->SetPlayRate(TargetRate);
	}
	if (!bAnimLooping && !bAnimPlaying && IdleAnim && !bMoving && !bFalling && CurrentAnim != IdleAnim)
	{
		M->PlayAnimation(IdleAnim, true);
		CurrentAnim = IdleAnim;
		bAnimLooping = true;
		bAnimPlaying = true;
	}
}

void AStarFallCharacter::AlignFeetToFloor()
{
	// Baked poses use the boot outsole as their floor plane. CharacterMovement keeps
	// a small clearance below the capsule and resets the mesh offset on crouch.
	const auto* Movement = GetCharacterMovement();
	if (Movement->IsMovingOnGround() && Movement->CurrentFloor.IsWalkableFloor())
		GroundPlaneOffset = FMath::Max(0.f, Movement->CurrentFloor.GetDistanceToFloor());
	const float StandingHeight = GetClass()->GetDefaultObject<ACharacter>()->GetCapsuleComponent()->GetUnscaledCapsuleHalfHeight();
	const float ScaleZ = FMath::Max(UE_SMALL_NUMBER, GetCapsuleComponent()->GetComponentScale().Z);
	const float RelativeZ = StandingHeight - GetCapsuleComponent()->GetUnscaledCapsuleHalfHeight() - GroundPlaneOffset / ScaleZ;
	const FVector MeshOffset = StandingMeshRelativeLocation + FVector::UpVector * RelativeZ;
	if (!GetMesh()->GetRelativeLocation().Equals(MeshOffset, .01f))
	{
		GetMesh()->SetRelativeLocation(MeshOffset);
		BaseTranslationOffset = MeshOffset;
	}
}

AStarFallShip* AStarFallCharacter::FindBoardableShip() const
{
	AStarFallShip* Best = nullptr;
	float BestD = BoardReach;
	for (TActorIterator<AStarFallShip> It(GetWorld()); It; ++It)
	{
		if (It->Pilot) continue;
		// distance to the hull's box, not its centre (a 60 m galleon is boarded from its side)
		const FBox Box = It->Body->Bounds.GetBox();
		const float D = FMath::Sqrt(Box.ComputeSquaredDistanceToPoint(GetActorLocation()));
		if (D < BestD) { BestD = D; Best = *It; }
	}
	return Best;
}

void AStarFallCharacter::OnInteract()
{
	if (HasAuthority()) ServerInteract_Implementation(); else ServerInteract();
}

AStarFallNPC* AStarFallCharacter::FindTalkableNPC() const
{
	AStarFallNPC* Best = nullptr; float BestD = 350.f;
	for (TActorIterator<AStarFallNPC> It(GetWorld()); It; ++It)
	{
		const float D = FVector::Dist(It->GetActorLocation(), GetActorLocation());
		if (D < BestD) { BestD = D; Best = *It; }
	}
	return Best;
}

void AStarFallCharacter::ServerInteract_Implementation()
{
	if (AStarFallNPC* N = FindTalkableNPC()) { N->Talk(this); return; }   // talking wins over boarding
	if (AStarFallShip* Ship = FindBoardableShip()) Ship->Board(this);
}

void AStarFallCharacter::OnBoard()
{
	if (HasAuthority()) RideBoard(); else ServerBoard();
}

void AStarFallCharacter::ServerBoard_Implementation() { RideBoard(); }

void AStarFallCharacter::RideBoard()
{
	if (!HasAuthority() || !GetController()) return;
	FActorSpawnParameters P;
	P.SpawnCollisionHandlingOverride = ESpawnActorCollisionHandlingMethod::AlwaysSpawn;
	const FVector Feet = GetActorLocation() - FVector(0, 0, GetCapsuleComponent()->GetScaledCapsuleHalfHeight());
	UClass* SpawnClass = BoardClass.Get();
	if (!SpawnClass) SpawnClass = AStarFallBoard::StaticClass();
	AStarFallBoard* B = GetWorld()->SpawnActor<AStarFallBoard>(SpawnClass, Feet + FVector(0, 0, 60.f), FRotator(0.f, GetActorRotation().Yaw, 0.f), P);
	if (B && !B->Mount(this)) B->Destroy();
}

void AStarFallCharacter::UpdateRidePose(bool bRiding)
{
	USkeletalMeshComponent* SourceMesh = GetMesh();
	if (bRiding != bRidePoseOn)
	{
		bRidePoseOn = bRiding;
		if (bRiding && SourceMesh && SourceMesh->GetSkeletalMeshAsset())
		{
			OnAimStop();
			bBlasterDrawn = false;
			bFireHeld = false;
			bHolstering = false;
			UpperActionEndTime = 0.f;
			UpperClip = nullptr;
			UpperBodySource->SetComponentTickEnabled(false);
			Blaster->SetVisibility(false);
			bAimPoseOn = false;
			// Freeze a neutral source pose. The rider's hands, feet and torso are
			// positioned procedurally below; a looping idle clip must not leak in.
			SourceMesh->SetPosition(0.f, false);
			SourceMesh->Stop();
			SourceMesh->SetPlayRate(0.f);
			CurrentAnim = nullptr;
			bAnimLooping = false;
			bAnimPlaying = false;
			RidePose->SetSkinnedAssetAndUpdate(SourceMesh->GetSkeletalMeshAsset());
			RidePose->SetRelativeTransform(SourceMesh->GetRelativeTransform());
			for (int32 i = 0; i < SourceMesh->GetNumMaterials(); ++i) RidePose->SetMaterial(i, SourceMesh->GetMaterial(i));
		}
		else if (SourceMesh)
		{
			// The next on-foot tick restarts the idle or locomotion clip normally.
			SourceMesh->SetPlayRate(1.f);
			CurrentAnim = nullptr;
			bAnimLooping = false;
			bAnimPlaying = false;
			bAimPoseOn = false;
		}
		RidePose->SetVisibility(bRiding || bAimPoseOn);
		if (SourceMesh) SourceMesh->SetVisibility(!(bRiding || bAimPoseOn));
		Blaster->SetVisibility(false);
	}
	if (!bRiding || !SourceMesh) return;
	RidePose->SetRelativeTransform(SourceMesh->GetRelativeTransform());
	RidePose->CopyPoseFromSkeletalComponent(SourceMesh);
	const EBoneSpaces::Type W = EBoneSpaces::WorldSpace;
	AStarFallBoard* Bd = Cast<AStarFallBoard>(GetAttachParentActor());
	if (!Bd || RidePose->GetBoneIndex(TEXT("Hips")) == INDEX_NONE) return;
	const FTransform BT = Bd->GetActorTransform();
	const float Side = Bd->RiderSideSign();
	const FVector BoardFwd = BT.GetUnitAxis(EAxis::X);
	const FVector BoardUp = BT.GetUnitAxis(EAxis::Z);
	const FVector Out = BT.GetUnitAxis(EAxis::Y) * Side;   // away from the sail, on the rider's side
	const bool bRightFront = Side > 0.f;
	const FString FrontS(bRightFront ? TEXT("Right") : TEXT("Left"));
	const FString BackS(bRightFront ? TEXT("Left") : TEXT("Right"));
	auto Bn = [](const FString& Sd, const TCHAR* Part) { return FName(*(Sd + Part)); };
	auto BPos = [&](FName B) { return RidePose->GetBoneLocationByName(B, W); };

	// Windsurf stance from the references: deep crouch, low centre of gravity, knees at ~110-120 deg,
	// torso leaning back as a counterweight to the sail, feet planted, head looking ahead, double grip on the boom.
	const float Dt = FMath::Min(GetWorld()->GetDeltaSeconds(), 0.1f);
	RideSpd = FMath::FInterpTo(RideSpd, FMath::Clamp(Bd->Speed / FMath::Max(1.f, Bd->CruiseSpeed), 0.f, 1.3f), Dt, 2.5f);
	RideTurn = FMath::FInterpTo(RideTurn, FMath::Clamp(Bd->SailAngle / FMath::Max(1.f, Bd->MaxSailAngle), -1.f, 1.f), Dt, 4.f);
	RideBank = FMath::FInterpTo(RideBank, FMath::Clamp(Bd->GetActorRotation().Roll, -35.f, 35.f), Dt, 7.f);
	const float Spd = FMath::Min(RideSpd, 1.f);

	// Neutral: both hands on the mast. As the sail fills/turns, the back hand moves
	// down the boom to trim it; the front hand stays on the mast as the steering brace.
	const float BoomBlend = FMath::Clamp(RideSpd * 1.5f + FMath::Abs(RideTurn) * 0.7f, 0.f, 1.f);
	const FVector H0 = Bd->MastHandHold(0);
	const FVector H1 = FMath::Lerp(Bd->MastHandHold(1), Bd->HandHold(1), BoomBlend);
	const FVector F0 = Bd->FootHold(0), F1 = Bd->FootHold(1);
	const FVector FootMid = (F0 + F1) * 0.5f;

	// ---- Stable low stance: feet stay anchored; no idle-cycle breathing or hip bob ----
	const float HipH = Bd->RiderHipHeight + Bd->RiderHipHeightAtSpeed * Spd + Bd->RiderHipHeightAtTurn * FMath::Abs(RideTurn);
	const FVector HipTarget = FootMid + BoardUp * HipH + BoardFwd * (Bd->RiderHipForwardOffset + RideTurn * Bd->RiderHipForwardAtTurn)
		+ Out * (Bd->RiderHipSideOffset + Bd->RiderHipSideAtSpeed * Spd + Bd->RiderHipSideAtTurn * FMath::Abs(RideTurn));
	RidePose->SetBoneLocationByName(TEXT("Hips"), HipTarget, W);

	// ---- Torso counterweight: pitch about the board's cross-axis, not its long axis.
	// The old long-axis rotation twisted the shoulders; the actor already banks with the board.
	const float BackLean = Bd->RiderLean + Bd->RiderLeanAtSpeed * Spd + Bd->RiderLeanAtTurn * FMath::Abs(RideTurn);
	{
		const FVector BoardRight = BT.GetUnitAxis(EAxis::Y);
		const FQuat BackQ(BoardRight, FMath::DegreesToRadians(-BackLean));
		const float OutwardLean = Bd->RiderCounterLean + Bd->RiderCounterLeanAtTurn * FMath::Abs(RideTurn);
		// The board is pushed left by the wind; the rider's upper body counters to the right.
		const FQuat BankQ(BoardFwd, FMath::DegreesToRadians(-RideBank * Bd->RiderBankCounter - Side * OutwardLean));
		const FQuat SpineQ = BankQ * BackQ * RidePose->GetBoneRotationByName(TEXT("Spine"), W).Quaternion();
		RidePose->SetBoneRotationByName(TEXT("Spine"), SpineQ.Rotator(), W);
	}

	// ---- Slide the body toward the boom until both hands can reach it ----
	const FVector MastWristDir = (Out * 0.98f + BoardFwd * 0.05f).GetSafeNormal();
	const FVector BoomWristDir = (Out * 0.75f + BoardUp * 0.66f).GetSafeNormal();
	const FVector WristDir = FMath::Lerp(MastWristDir, BoomWristDir, BoomBlend).GetSafeNormal();
	auto PalmLen = [&](const FString& Sd) { return FMath::Max(5.f, FVector::Dist(BPos(Bn(Sd, TEXT("MiddleProximal"))), BPos(Bn(Sd, TEXT("Hand"))))); };
	auto ArmReach = [&](const FString& Sd) { const FName U = Bn(Sd, TEXT("UpperArm")), L = Bn(Sd, TEXT("LowerArm")), H = Bn(Sd, TEXT("Hand")); return FVector::Dist(BPos(U), BPos(L)) + FVector::Dist(BPos(L), BPos(H)); };
	const FVector T0 = H0 + WristDir * (PalmLen(FrontS) * 1.05f) + BoardUp * 3.f;
	const FVector T1 = H1 + WristDir * (PalmLen(BackS) * 1.05f) + BoardUp * 3.f;
	const float Reach0 = ArmReach(FrontS) * 0.97f, Reach1 = ArmReach(BackS) * 0.97f;
	for (int32 It = 0; It < 12; ++It)
	{
		const FVector S0 = BPos(Bn(FrontS, TEXT("UpperArm"))), S1 = BPos(Bn(BackS, TEXT("UpperArm")));
		const float E0 = FVector::Dist(S0, T0) - Reach0, E1 = FVector::Dist(S1, T1) - Reach1;
		if (FMath::Max(E0, E1) <= 0.25f) break;
		const FVector Dir = (E0 > E1 ? T0 - S0 : T1 - S1).GetSafeNormal();
		FVector Slide = Dir - BoardUp * FVector::DotProduct(Dir, BoardUp);   // keep the crouch height
		if (!Slide.Normalize()) break;
		RidePose->SetBoneLocationByName(TEXT("Hips"), BPos(TEXT("Hips")) + Slide * FMath::Max(E0, E1) * 0.7f, W);
	}

	// ---- Legs: knees bent forward over the toes (~110-120 deg), feet planted flat on the deck ----
	const FVector KneeHintFront = (BoardFwd - Out * Bd->RiderKneeForward + BoardUp * Bd->RiderKneeUp).GetSafeNormal() * Bd->RiderKneeReach;
	const FVector KneeHintBack = (BoardFwd + Out * Bd->RiderKneeSpread + BoardUp * Bd->RiderKneeUp).GetSafeNormal() * Bd->RiderKneeReach;
	AimArm(Bn(FrontS, TEXT("UpperLeg")), Bn(FrontS, TEXT("LowerLeg")), Bn(FrontS, TEXT("Foot")), F0 + BoardUp * Bd->RiderAnkleHeight, KneeHintFront);
	AimArm(Bn(BackS, TEXT("UpperLeg")), Bn(BackS, TEXT("LowerLeg")), Bn(BackS, TEXT("Foot")), F1 + BoardUp * Bd->RiderAnkleHeight, KneeHintBack);
	const FRotator FrontFootRot = FRotationMatrix::MakeFromXZ((BoardFwd - Out * Bd->RiderToeIn).GetSafeNormal(), BoardUp).Rotator();
	const FRotator BackFootRot = FRotationMatrix::MakeFromXZ((BoardFwd - Out * Bd->RiderToeIn * 0.5f).GetSafeNormal(), BoardUp).Rotator();
	RidePose->SetBoneRotationByName(Bn(FrontS, TEXT("Foot")), FrontFootRot, W);
	RidePose->SetBoneRotationByName(Bn(BackS, TEXT("Foot")), BackFootRot, W);

	// ---- Head: looks ahead toward the bow, split between neck and head so it does not over-twist ----
	const float HeadYaw = 55.f * Side;
	if (RidePose->GetBoneIndex(TEXT("Neck")) != INDEX_NONE)
	{
		const FQuat Q(BoardUp, FMath::DegreesToRadians(HeadYaw * 0.55f));
		RidePose->SetBoneRotationByName(TEXT("Neck"), (Q * RidePose->GetBoneRotationByName(TEXT("Neck"), W).Quaternion()).Rotator(), W);
	}
	if (RidePose->GetBoneIndex(TEXT("Head")) != INDEX_NONE)
	{
		const FQuat Q(BoardUp, FMath::DegreesToRadians(HeadYaw * 0.45f));
		RidePose->SetBoneRotationByName(TEXT("Head"), (Q * RidePose->GetBoneRotationByName(TEXT("Head"), W).Quaternion()).Rotator(), W);
	}

	// ---- Arms: both hands on the boom, elbows down and out; 2-bone IK puts the wrists on the bar ----
	auto Grip = [&](int32 Idx, const FString& Sd, const FVector& Hold, const FVector& Hint)
	{
		const FName U = Bn(Sd, TEXT("UpperArm")), Lo = Bn(Sd, TEXT("LowerArm")), H = Bn(Sd, TEXT("Hand")), Mid = Bn(Sd, TEXT("MiddleProximal"));
		if (RidePose->GetBoneIndex(Mid) == INDEX_NONE) { AimArm(U, Lo, H, Hold, Hint); return; }
		FQuat SockRot;
		if (Bd->HandSocketRot(Idx, SockRot))
		{	// socket placed on the hand in the mesh editor: the wrist sits on the socket and the hand takes its rotation
			AimArm(U, Lo, H, Hold, Hint);
			RidePose->SetBoneRotationByName(H, SockRot.Rotator(), W);
		}
		else
		{
			const float L = FMath::Max(5.f, FVector::Dist(BPos(Mid), BPos(H)));
			AimArm(U, Lo, H, Hold + WristDir * (L * 1.05f) + BoardUp * 3.f, Hint);
			const FVector Wr = BPos(H), Kn = BPos(Mid);
			RidePose->SetBoneRotationByName(H, (FQuat::FindBetweenVectors(Kn - Wr, -WristDir) * RidePose->GetBoneRotationByName(H, W).Quaternion()).Rotator(), W);
		}
		// curl axis: turns the fingers from -WristDir toward -BoardUp, wrapping them over and under the bar
		const FVector Fingers = -WristDir;
		const FVector Ax = FVector::CrossProduct(Fingers, -BoardUp).GetSafeNormal();
		static const TCHAR* FingersB[] = { TEXT("Index"), TEXT("Middle"), TEXT("Ring"), TEXT("Little") };
		static const TCHAR* JointsB[] = { TEXT("Proximal"), TEXT("Intermediate"), TEXT("Distal") };
		static const float CurlB[] = { 55.f, 70.f, 45.f };
		static float CurlK = -1.f; if (CurlK < 0.f) { CurlK = 1.f; FParse::Value(FCommandLine::Get(), TEXT("sfcurl="), CurlK); }
		for (const TCHAR* F : FingersB)
			for (int32 j = 0; j < 3; ++j)
			{
				const FName B(*(Sd + F + JointsB[j]));
				if (RidePose->GetBoneIndex(B) == INDEX_NONE) continue;
				const FQuat Q(Ax, FMath::DegreesToRadians(CurlB[j] * CurlK));
				RidePose->SetBoneRotationByName(B, (Q * RidePose->GetBoneRotationByName(B, W).Quaternion()).Rotator(), W);
			}
		for (int32 j = 0; j < 3; ++j)   // thumb wraps under the near side of the bar
		{
			const FName B(*(Sd + TEXT("Thumb") + JointsB[j]));
			if (RidePose->GetBoneIndex(B) == INDEX_NONE) continue;
			const FQuat Q(Ax, FMath::DegreesToRadians(25.f * CurlK));
			RidePose->SetBoneRotationByName(B, (Q * RidePose->GetBoneRotationByName(B, W).Quaternion()).Rotator(), W);
		}
	};
	// The elbows flex in opposite directions as the sail is pulled across the wind.
	const float SailPull = RideTurn * 0.35f;
	Grip(0, FrontS, H0, -BoardUp + Out * 0.8f + BoardFwd * (0.15f - SailPull));
	Grip(1, BackS, H1, -BoardUp + Out * 0.8f - BoardFwd * (0.15f + SailPull));

	if (FParse::Param(FCommandLine::Get(), TEXT("sfposelog")))
	{
		static double LastLog = 0.0;
		if (FPlatformTime::Seconds() - LastLog > 1.0)
		{
			LastLog = FPlatformTime::Seconds();
			const FTransform Inv = BT.Inverse();
			const FVector HipsB = Inv.TransformPosition(BPos(TEXT("Hips")));
			const FVector HandFB = Inv.TransformPosition(BPos(Bn(FrontS, TEXT("Hand"))));
			const FVector HandBB = Inv.TransformPosition(BPos(Bn(BackS, TEXT("Hand"))));
			const FVector FootFB = Inv.TransformPosition(BPos(Bn(FrontS, TEXT("Foot"))));
			const FVector FootBB = Inv.TransformPosition(BPos(Bn(BackS, TEXT("Foot"))));
			UE_LOG(LogTemp, Display, TEXT("SFPose: hipsZ=%.0f  footZ=[%.0f %.0f]  wrist->bar=[%.0f %.0f]  hands=([%.0f %.0f %.0f] [%.0f %.0f %.0f])"),
				HipsB.Z, FootFB.Z, FootBB.Z,
				FVector::Dist(BPos(Bn(FrontS, TEXT("Hand"))), H0), FVector::Dist(BPos(Bn(BackS, TEXT("Hand"))), H1),
				HandFB.X, HandFB.Y, HandFB.Z, HandBB.X, HandBB.Y, HandBB.Z);
		}
	}
}

void AStarFallCharacter::UpdateAimPose(bool bAimingNow)
{
	USkeletalMeshComponent* SourceMesh = GetMesh();
	if (!SourceMesh || !SourceMesh->GetSkeletalMeshAsset() || !RidePose || bRidePoseOn) return;
	const bool bUpperAction = GetWorld()->GetTimeSeconds() < UpperActionEndTime;
	if (!bUpperAction) bHolstering = false;
	const bool bArmed = !bInParkour && (bAimingNow || bBlasterDrawn || bReloading || bFireHeld || bShotRequested || bUpperAction);
	const bool bProceduralTraversal = bInParkour && (bClimbingWall ? !ClimbAnim : !VaultAnim);
	const bool bAdjustCrouch = IsCrouched() && !CrouchAnim;
	const bool bWantPose = bArmed || bAdjustCrouch || bProceduralTraversal || bClimbingWall;
	if (bWantPose != bAimPoseOn)
	{
		bAimPoseOn = bWantPose;
		if (bWantPose)
		{
			RidePose->SetSkinnedAssetAndUpdate(SourceMesh->GetSkeletalMeshAsset());
			RidePose->SetRelativeTransform(SourceMesh->GetRelativeTransform());
			for (int32 I = 0; I < SourceMesh->GetNumMaterials(); ++I) RidePose->SetMaterial(I, SourceMesh->GetMaterial(I));
			RidePose->CopyPoseFromSkeletalComponent(SourceMesh);
			SourceMesh->SetVisibility(false);
			RidePose->SetVisibility(true);
		}
		else
		{
			UpperClip = nullptr;
			UpperBodySource->SetComponentTickEnabled(false);
			RidePose->SetVisibility(false);
			RidePose->SetOwnerNoSee(false);
			SourceMesh->SetVisibility(true);
			SourceMesh->SetOwnerNoSee(bWasFirstPerson);
		}
	}
	const bool bShowBlaster = BlasterAsset && !bInParkour && bArmed
		&& RidePose->GetBoneIndex(TEXT("RightHand")) != INDEX_NONE;
	Blaster->SetVisibility(bShowBlaster);
	if (!bWantPose) return;

	RidePose->SetRelativeTransform(SourceMesh->GetRelativeTransform());
	RidePose->CopyPoseFromSkeletalComponent(SourceMesh);
	if (bArmed)
		ApplyUpperPose(IsCrouched() || CurrentAnim == StandAnim || GetCharacterMovement()->IsFalling());
	const EBoneSpaces::Type W = EBoneSpaces::WorldSpace;
	const FVector Forward = (bAimingNow || bFireHeld) && Controller ? Controller->GetControlRotation().Vector() : GetActorForwardVector();
	const FVector Right = GetActorRightVector();
	const FVector Up = FVector::UpVector;
	if (bAdjustCrouch)
	{
		const FVector LeftFoot = RidePose->GetBoneLocationByName(TEXT("LeftFoot"), W);
		const FVector RightFoot = RidePose->GetBoneLocationByName(TEXT("RightFoot"), W);
		const FVector Hips = RidePose->GetBoneLocationByName(TEXT("Hips"), W);
		RidePose->SetBoneLocationByName(TEXT("Hips"), Hips - Up * 19.f, W);
		AimArm(TEXT("LeftUpperLeg"), TEXT("LeftLowerLeg"), TEXT("LeftFoot"), LeftFoot, Forward * 0.9f + Up * 0.4f);
		AimArm(TEXT("RightUpperLeg"), TEXT("RightLowerLeg"), TEXT("RightFoot"), RightFoot, Forward * 0.9f + Up * 0.4f);
	}
	if (bProceduralTraversal)
	{
		const bool bClimbing = ParkourEndLocation.Z - ParkourStartLocation.Z > MaxVaultHeight;
		const float HandHeight = bClimbing ? 92.f : 72.f;
		const FVector LeftHand = GetActorLocation() + Forward * 42.f - Right * 19.f + Up * HandHeight;
		const FVector RightHand = GetActorLocation() + Forward * 42.f + Right * 19.f + Up * HandHeight;
		AimArm(TEXT("LeftUpperArm"), TEXT("LeftLowerArm"), TEXT("LeftHand"), LeftHand, -Up - Right * 0.4f);
		AimArm(TEXT("RightUpperArm"), TEXT("RightLowerArm"), TEXT("RightHand"), RightHand, -Up + Right * 0.4f);
		const FVector LeftKnee = RidePose->GetBoneLocationByName(TEXT("LeftFoot"), W) + Forward * (bClimbing ? 18.f : 12.f) + Up * (bClimbing ? 26.f : 18.f);
		const FVector RightKnee = RidePose->GetBoneLocationByName(TEXT("RightFoot"), W) + Forward * (bClimbing ? 18.f : 12.f) + Up * (bClimbing ? 26.f : 18.f);
		AimArm(TEXT("LeftUpperLeg"), TEXT("LeftLowerLeg"), TEXT("LeftFoot"), LeftKnee, Forward + Up * 0.5f);
		AimArm(TEXT("RightUpperLeg"), TEXT("RightLowerLeg"), TEXT("RightFoot"), RightKnee, Forward + Up * 0.5f);
	}
	if (bClimbingWall && ClimbAnim)
	{
		const float Phase = (GetWorld()->GetTimeSeconds() - ParkourStartTime) / ParkourDuration;
		const float GripWeight = FMath::SmoothStep(.13f, .24f, Phase) * (1.f - FMath::SmoothStep(.60f, .76f, Phase));
		if (GripWeight > 0.f)
		{
			const FVector Rail = WallEdge + WallForward * 3.f + Up * 3.f;
			const FVector Across = FVector::CrossProduct(Up, WallForward);
			const FVector L = RidePose->GetBoneLocationByName(TEXT("LeftHand"), W);
			const FVector R = RidePose->GetBoneLocationByName(TEXT("RightHand"), W);
			AimArm(TEXT("LeftUpperArm"), TEXT("LeftLowerArm"), TEXT("LeftHand"), FMath::Lerp(L, Rail - Across * 19.f, GripWeight), -Across - Up);
			AimArm(TEXT("RightUpperArm"), TEXT("RightLowerArm"), TEXT("RightHand"), FMath::Lerp(R, Rail + Across * 19.f, GripWeight), Across - Up);
		}
	}
	if (bShowBlaster)
	{
		FVector Barrel = Forward;
		if (UpperClip == EquipAnim && bUpperAction)
		{
			const float Fraction = FMath::Clamp(UpperBodySource->GetPosition() / EquipAnim->GetPlayLength(), 0.f, 1.f);
			Barrel = FMath::Lerp((Forward * .35f - Up).GetSafeNormal(), Forward, FMath::SmoothStep(.33f, .85f, Fraction)).GetSafeNormal();
		}
		const FQuat PistolRotation = FRotationMatrix::MakeFromYZ(Barrel, Up).ToQuat();
		const float Scale = 32.f / FMath::Max(1.f, BlasterAsset->GetBoundingBox().GetSize().GetMax());
		// Follow the animated firing hand. Tilt the arms about the chest when the player aims vertically.
		const FVector Chest = RidePose->GetBoneLocationByName(TEXT("UpperChest"), W);
		const FQuat Tilt(Right, -FMath::Asin(FMath::Clamp(Forward.Z, -1.0, 1.0)));
		const FVector AnimatedGrip = RidePose->GetBoneLocationByName(TEXT("RightHand"), W);
		if (!Tilt.IsIdentity())
		{
			AimArm(TEXT("RightUpperArm"), TEXT("RightLowerArm"), TEXT("RightHand"),
				Chest + Tilt.RotateVector(AnimatedGrip - Chest), -Up + Right * 0.35f);
		}
		const FVector Palm = RidePose->GetBoneLocationByName(TEXT("RightHand"), W);
		if (!bReloading && !(UpperClip == EquipAnim && bUpperAction))
		{
			const FVector Support = Palm + PistolRotation.RotateVector(FVector(4.f, 4.f, -1.5f));
			AimArm(TEXT("LeftUpperArm"), TEXT("LeftLowerArm"), TEXT("LeftHand"), Support, -Up - Right * 0.35f);
		}
		const FVector Grip = Blaster->GetSocketTransform(TEXT("Grip"), RTS_Component).GetLocation();
		const FVector Origin = Palm - PistolRotation.RotateVector(Grip * Scale);
		Blaster->SetWorldTransform(FTransform(PistolRotation, Origin, FVector(Scale)));
	}
	// Publish the solved pose with this frame's capsule transform. Otherwise a
	// moving capsule can carry the previous frame's wrists or boots off a contact.
	RidePose->RefreshBoneTransforms();
}

void AStarFallCharacter::AimArm(FName Upper, FName Lower, FName Hand, const FVector& Target, const FVector& BendHint)
{
	const EBoneSpaces::Type W = EBoneSpaces::WorldSpace;
	if (RidePose->GetBoneIndex(Upper) == INDEX_NONE || RidePose->GetBoneIndex(Lower) == INDEX_NONE) return;
	const FVector S = RidePose->GetBoneLocationByName(Upper, W);
	const FVector E = RidePose->GetBoneLocationByName(Lower, W);
	const FVector H = RidePose->GetBoneLocationByName(Hand, W);
	const float L1 = FVector::Dist(S, E), L2 = FVector::Dist(E, H);
	if (L1 < 1.f || L2 < 1.f) return;

	FVector ToTarget = Target - S;
	float D = ToTarget.Size();
	if (D < 1.f) return;
	const FVector Dir = ToTarget / D;
	D = FMath::Clamp(D, FMath::Abs(L1 - L2) + 0.5f, L1 + L2 - 0.5f);

	// Bend direction: the hint projected off the root->target line (down/out for elbows, forward for knees).
	FVector Bend = BendHint - Dir * FVector::DotProduct(BendHint, Dir);
	if (Bend.IsNearlyZero())
	{
		Bend = (E - S) - Dir * FVector::DotProduct(E - S, Dir);
		if (Bend.IsNearlyZero()) Bend = FVector::CrossProduct(Dir, FVector::UpVector);
		if (Bend.IsNearlyZero()) Bend = FVector::CrossProduct(Dir, FVector::RightVector);
	}
	Bend.Normalize();

	// Law of cosines: where the elbow/knee must sit so the end bone can reach the target.
	const float CosA = FMath::Clamp((L1 * L1 + D * D - L2 * L2) / (2.f * L1 * D), -1.f, 1.f);
	const float SinA = FMath::Sqrt(FMath::Max(0.f, 1.f - CosA * CosA));
	const FVector JointTarget = S + (Dir * CosA + Bend * SinA) * L1;

	FQuat Q = FQuat::FindBetweenVectors(E - S, JointTarget - S);
	RidePose->SetBoneRotationByName(Upper, (Q * RidePose->GetBoneRotationByName(Upper, W).Quaternion()).Rotator(), W);

	// Forearm/shin onto the actual target.
	const FVector E2 = RidePose->GetBoneLocationByName(Lower, W);
	const FVector H2 = RidePose->GetBoneLocationByName(Hand, W);
	Q = FQuat::FindBetweenVectors(H2 - E2, Target - E2);
	RidePose->SetBoneRotationByName(Lower, (Q * RidePose->GetBoneRotationByName(Lower, W).Quaternion()).Rotator(), W);
}
