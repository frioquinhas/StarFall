#pragma once

#include "CoreMinimal.h"
#include "GameFramework/Character.h"
#include "InputActionValue.h"
#include "StarFallCharacter.generated.h"

class USpringArmComponent;
class UCameraComponent;
class UInputMappingContext;
class UInputAction;
class UAnimSequence;
class UStaticMesh;
class UStaticMeshComponent;
class AStarFallBoard;

/** Available on-foot character choices (set from the pre-game menu). */
USTRUCT(BlueprintType)
struct FStarFallCharacterChoice
{
	GENERATED_BODY()

	UPROPERTY(EditAnywhere, BlueprintReadOnly) FText DisplayName;
	UPROPERTY(EditAnywhere, BlueprintReadOnly) FString MeshPath;
	UPROPERTY(EditAnywhere, BlueprintReadOnly) FString SkeletonPath;
};

/** On-foot pirate: third-person GTA-style controls, replicated movement, input built in code. */
UCLASS(BlueprintType, Blueprintable)
class STARFALL_API AStarFallCharacter : public ACharacter
{
	GENERATED_BODY()
public:
	AStarFallCharacter();

	virtual void Tick(float DeltaSeconds) override;
	virtual void SetupPlayerInputComponent(UInputComponent* PlayerInputComponent) override;
	virtual void PawnClientRestart() override;

	UPROPERTY(VisibleAnywhere, BlueprintReadOnly) TObjectPtr<USpringArmComponent> CameraBoom;
	UPROPERTY(VisibleAnywhere, BlueprintReadOnly) TObjectPtr<UCameraComponent> Camera;
	/** Copy of the body used while riding the sail board: both arms are posed by code onto the boom. */
	UPROPERTY(VisibleAnywhere) TObjectPtr<class UPoseableMeshComponent> RidePose;
	/** Grip points relative to the rider (x forward, y right, z up from the capsule centre). */
	UPROPERTY(EditAnywhere, Category = "Ride") float RideCrouch = 16.f;
	UPROPERTY(EditAnywhere, Category = "Ride") FVector GripLeft = FVector(48.f, -24.f, 42.f);
	UPROPERTY(EditAnywhere, Category = "Ride") FVector GripRight = FVector(48.f, 24.f, 42.f);

	/** Model height in cm the mesh is fitted to. */
	UPROPERTY(EditAnywhere, Category = "Look") float BodyHeight = 185.f;
	/** Yaw that turns the imported model to face the actor's +X. */
	UPROPERTY(EditAnywhere, Category = "Look") float MeshYawOffset = -90.f;
	/** Locomotion clips retargeted to the Captain's skeleton. */
	UPROPERTY(EditAnywhere, Category = "Look") TObjectPtr<UAnimSequence> MoveAnim;
	UPROPERTY(EditAnywhere, Category = "Look") TObjectPtr<UAnimSequence> IdleAnim;
	UPROPERTY(EditAnywhere, Category = "Look") TObjectPtr<UAnimSequence> RunAnim;
	UPROPERTY(EditAnywhere, Category = "Look") TObjectPtr<UAnimSequence> JumpAnim;
	UPROPERTY(EditAnywhere, Category = "Look") TObjectPtr<UAnimSequence> FallAnim;
	UPROPERTY(EditAnywhere, Category = "Look") TObjectPtr<UAnimSequence> LandAnim;
	UPROPERTY(EditAnywhere, Category = "Animation|Parkour") TObjectPtr<UAnimSequence> CrouchAnim;
	UPROPERTY(EditAnywhere, Category = "Animation|Parkour") TObjectPtr<UAnimSequence> CrouchWalkAnim;
	UPROPERTY(EditAnywhere, Category = "Animation|Parkour") TObjectPtr<UAnimSequence> CrouchBackAnim;
	UPROPERTY(EditAnywhere, Category = "Animation|Parkour") TObjectPtr<UAnimSequence> CrouchLeftAnim;
	UPROPERTY(EditAnywhere, Category = "Animation|Parkour") TObjectPtr<UAnimSequence> CrouchRightAnim;
	UPROPERTY(EditAnywhere, Category = "Animation|Parkour") TObjectPtr<UAnimSequence> KneelAnim;
	UPROPERTY(EditAnywhere, Category = "Animation|Parkour") TObjectPtr<UAnimSequence> StandAnim;
	UPROPERTY(EditAnywhere, Category = "Animation|Parkour") TObjectPtr<UAnimSequence> VaultAnim;
	UPROPERTY(EditAnywhere, Category = "Animation|Parkour") TObjectPtr<UAnimSequence> ClimbAnim;
	UPROPERTY(EditAnywhere, Category = "Animation|Combat") TObjectPtr<UAnimSequence> AimAnim;
	UPROPERTY(EditAnywhere, Category = "Animation|Combat") TObjectPtr<UAnimSequence> AimWalkAnim;
	UPROPERTY(EditAnywhere, Category = "Animation|Combat") TObjectPtr<UAnimSequence> AimBackAnim;
	UPROPERTY(EditAnywhere, Category = "Animation|Combat") TObjectPtr<UAnimSequence> AimLeftAnim;
	UPROPERTY(EditAnywhere, Category = "Animation|Combat") TObjectPtr<UAnimSequence> AimRightAnim;
	UPROPERTY(EditAnywhere, Category = "Animation|Combat") TObjectPtr<UAnimSequence> FireAnim;
	UPROPERTY(EditAnywhere, Category = "Animation|Combat") TObjectPtr<UAnimSequence> ReloadAnim;
	UPROPERTY(EditAnywhere, Category = "Animation|Combat") TObjectPtr<UAnimSequence> EquipAnim;
	UPROPERTY(EditAnywhere, Category = "Animation|Combat") TObjectPtr<UAnimSequence> PistolJogAnim;
	/** The pistol mesh supplies the Grip and Muzzle sockets. */
	UPROPERTY(EditAnywhere, Category = "Combat") TObjectPtr<UStaticMesh> BlasterAsset;
	UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category = "Combat", meta = (AllowPrivateAccess = "true")) TObjectPtr<UStaticMeshComponent> Blaster;

	UPROPERTY(EditAnywhere, Category = "Look") float InitialPitch = -1.f;
	/** Mouse wheel camera zoom (spring arm distance). */
	UPROPERTY(EditAnywhere, Category = "Look") float MinCameraDistance = 0.f;
	UPROPERTY(EditAnywhere, Category = "Look") float MaxCameraDistance = 800.f;
	UPROPERTY(EditAnywhere, Category = "Look") float CameraZoomStep = 70.f;
	UPROPERTY(EditAnywhere, Category = "Camera") float AimCameraDistance = 220.f;
	UPROPERTY(EditAnywhere, Category = "Camera") float FirstPersonThreshold = 95.f;
	UPROPERTY(EditAnywhere, Category = "Camera", meta = (ClampMin = "0")) float CameraCollisionPadding = 10.f;
	/** Speeds. */
	UPROPERTY(EditAnywhere, Category = "Movement") float WalkSpeed = 260.f;
	UPROPERTY(EditAnywhere, Category = "Movement") float SlowWalkSpeed = 120.f;
	UPROPERTY(EditAnywhere, Category = "Movement") float RunSpeed = 620.f;
	UPROPERTY(EditAnywhere, Category = "Movement") float CrouchSpeed = 155.f;
	UPROPERTY(EditAnywhere, Category = "Parkour") float MaxVaultHeight = 165.f;
	UPROPERTY(EditAnywhere, Category = "Parkour") float MaxClimbHeight = 285.f;

	/** Apply a character choice (mesh + scale fit). Called by the menu before play. */
	UFUNCTION(BlueprintCallable, Category = "Character") void ApplyCharacterChoice(const FStarFallCharacterChoice& Choice);
	UFUNCTION(BlueprintPure, Category = "Combat") bool IsAiming() const { return bAiming; }
	UFUNCTION(BlueprintPure, Category = "Camera") bool IsFirstPersonView() const { return bWasFirstPerson; }
	UFUNCTION(BlueprintPure, Category = "Combat") int32 GetBlasterAmmo() const { return CurrentAmmo; }
	UFUNCTION(BlueprintPure, Category = "Combat") int32 GetBlasterMagazineSize() const { return MagazineSize; }

protected:
	virtual void BeginPlay() override;

	void OnMove(const FInputActionValue& V);
	void OnLook(const FInputActionValue& V);
	void OnCameraZoom(const FInputActionValue& V);
	void OnJumpPressed();
	void OnAimStart();
	void OnAimStop();
	void OnFireStart();
	void OnFireStop();
	void OnReload();
	UFUNCTION(Server, Reliable) void ServerReload();
	void ToggleBlaster();
	void OnCrouchStart();
	void OnCrouchStop();
	void FireLaser();
	bool StartParkour();
	void SetCrouching(bool b);
	void PlayAction(UAnimSequence* Anim, float Duration);
	void PlayUpperAction(UAnimSequence* Anim, float Duration, bool bReverse = false);
	void ApplyUpperPose(bool bNeedAim);
	UAnimSequence* SelectDirectionalClip(UAnimSequence* Front, UAnimSequence* Back, UAnimSequence* Left, UAnimSequence* Right) const;
	void AdvanceParkour();
	UFUNCTION(Server, Reliable) void ServerFire(FVector_NetQuantize Muzzle, FVector_NetQuantizeNormal SightDirection);
	UFUNCTION(NetMulticast, Unreliable) void MulticastLaser(FVector_NetQuantize Start, FVector_NetQuantize End, bool bHit);
	void OnRunStart() { SetRunning(true); }
	void OnRunStop() { SetRunning(false); }
	void OnSlowWalkStart() { SetSlowWalk(true); }
	void OnSlowWalkStop() { SetSlowWalk(false); }
	void SetRunning(bool b);
	void SetSlowWalk(bool b);
	void OnMenuUp();
	void OnMenuDown();
	void OnMenuSelect();
	void OnMenuBack();
	UFUNCTION(Server, Reliable) void ServerSetRunning(bool b);
	UFUNCTION(Server, Reliable) void ServerSetSlowWalk(bool b);
	void OnInteract();
public:
	void OnBoard();
	UFUNCTION(Server, Reliable) void ServerBoard();
	UFUNCTION(Server, Reliable) void ServerInteract();
protected:

public:
	/** The nearest ship close enough to board (local query, used by the HUD prompt too). */
	class AStarFallShip* FindBoardableShip() const;
	void UpdateRidePose(bool bRiding);
	void UpdateAimPose(bool bAimingNow);
	void AimArm(FName Upper, FName Lower, FName Hand, const FVector& Target, const FVector& BendHint = FVector::ZeroVector);
	bool bRidePoseOn = false;
	float RideSpd = 0.f, RideTurn = 0.f, RideBank = 0.f;   // smoothed flight speed, turn and board bank driving the ride pose
	/** The NPC within talking distance, if any. */
	class AStarFallNPC* FindTalkableNPC() const;
	UPROPERTY(EditAnywhere, Category = "Interact") float BoardReach = 1500.f;
	/** Server: spawn the solar board under the captain and ride it. */
	void RideBoard();
	/** Blueprint subclass to use for the summoned board, so its anchors and rider pose can be tuned in the same Details panel. */
	UPROPERTY(EditAnywhere, Category = "Ride|Board") TSubclassOf<AStarFallBoard> BoardClass;
protected:

	void FitMesh();
	void AlignFeetToFloor();
	void BuildInput();

	UPROPERTY(Transient) TObjectPtr<UInputMappingContext> Mapping;
	UPROPERTY(Transient) TObjectPtr<UInputAction> MoveAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> LookAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> ZoomAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> JumpAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> RunAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> SlowWalkAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> AimAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> FireAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> ReloadAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> EquipAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> CrouchAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> InteractAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> BoardAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> MenuUpAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> MenuDownAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> MenuSelectAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> MenuBackAction;

	bool bAnimPlaying = false;
	bool bAnimLooping = false;
	bool bPitchApplied = false;
	bool bSlowWalk = false;
	bool bAiming = false;
	bool bFireHeld = false;
	bool bShotRequested = false;
	bool bBlasterDrawn = false;
	bool bCrouching = false;
	bool bInParkour = false;
	bool bClimbingWall = false;
	bool bWasCrouched = false;
	bool bHolstering = false;
	bool bReloading = false;
	bool bWasFirstPerson = false;
	bool bAimPoseOn = false;
	int32 CurrentAmmo = 30;
	int32 MagazineSize = 30;
	float NextShotTime = 0.f;
	float LastServerShotTime = 0.f;
	float ActionEndTime = 0.f;
	float UpperActionEndTime = 0.f;
	UPROPERTY(Transient) TObjectPtr<USkeletalMeshComponent> UpperBodySource;
	UPROPERTY(Transient) TObjectPtr<UAnimSequence> UpperClip;
	TArray<int32> UpperBodyBones;
	float ParkourStartTime = 0.f;
	float ParkourDuration = 0.65f;
	FVector ParkourStartLocation = FVector::ZeroVector;
	FVector ParkourEndLocation = FVector::ZeroVector;
	FVector WallEdge = FVector::ZeroVector;
	FVector WallForward = FVector::ForwardVector;
	float CameraArmCurrent = 330.f;
	float CameraFovCurrent = 82.f;
	float CameraZoomDistance = 330.f;
	float CameraFovTarget = 82.f;
	FVector StandingMeshRelativeLocation = FVector::ZeroVector;
	float GroundPlaneOffset = 0.f;
	FVector CameraOffsetCurrent = FVector(0.f, 55.f, 55.f);
	FVector CameraOffsetTarget = FVector(0.f, 55.f, 55.f);
	FTimerHandle ReloadTimer;
	/** Currently playing locomotion anim, used to avoid restarting the same clip every tick. */
	UPROPERTY(Transient) TObjectPtr<UAnimSequence> CurrentAnim;
};
