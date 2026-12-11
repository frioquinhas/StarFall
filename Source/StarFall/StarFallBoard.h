#pragma once

#include "CoreMinimal.h"
#include "GameFramework/Pawn.h"
#include "InputActionValue.h"
#include "StarFallBoard.generated.h"

class UBoxComponent;
class UStaticMeshComponent;
class USpringArmComponent;
class UCameraComponent;
class UInputMappingContext;
class UInputAction;
class UPointLightComponent;
class AStarFallCharacter;

/**
 * Solar surfboard: a hover board that skims ~1 m over whatever is below (sea, pier, decks).
 * The captain calls it with B, rides it standing on top, carves with A/D, orbits the camera with the mouse,
 * hops with Space. Server-authoritative like the ship; the rider is carried attached and visible.
 */
UCLASS(BlueprintType, Blueprintable)
class STARFALL_API AStarFallBoard : public APawn
{
	GENERATED_BODY()
public:
	AStarFallBoard();

	virtual void Tick(float DeltaSeconds) override;
	virtual void SetupPlayerInputComponent(UInputComponent* PlayerInputComponent) override;
	virtual void PawnClientRestart() override;
	virtual void GetLifetimeReplicatedProps(TArray<FLifetimeProperty>& OutLifetimeProps) const override;

	UPROPERTY(VisibleAnywhere) TObjectPtr<UBoxComponent> Body;
	UPROPERTY(VisibleAnywhere) TObjectPtr<UStaticMeshComponent> Deck;
	/** The sail rig turns about the mast foot: the rider trims it to steer, the wind makes it breathe. */
	UPROPERTY(VisibleAnywhere) TObjectPtr<USceneComponent> SailPivot;
	UPROPERTY(VisibleAnywhere) TObjectPtr<UStaticMeshComponent> Sail;
	UPROPERTY(VisibleAnywhere) TObjectPtr<UStaticMeshComponent> GripBar;
	UPROPERTY(VisibleAnywhere) TObjectPtr<UStaticMeshComponent> GripStrutA;
	UPROPERTY(VisibleAnywhere) TObjectPtr<UStaticMeshComponent> GripStrutB;
	UPROPERTY(VisibleAnywhere) TObjectPtr<UPointLightComponent> Glow;
	UPROPERTY(VisibleAnywhere) TObjectPtr<class UStarFallThrusters> Thrusters;
	UPROPERTY(VisibleAnywhere) TObjectPtr<USpringArmComponent> CameraBoom;
	UPROPERTY(VisibleAnywhere) TObjectPtr<UCameraComponent> Camera;

	UPROPERTY(EditAnywhere, Category = "Board") float FitLength = 230.f;
	UPROPERTY(EditAnywhere, Category = "Board") float DeckYawOffset = -90.f;
	UPROPERTY(EditAnywhere, Category = "Board") float HoverHeight = 90.f;
	/** Deck surface height as a fraction of the model height (the sail makes the bounds tall). */
	UPROPERTY(EditAnywhere, Category = "Board") float DeckFrac = 0.14f;
	/** Mesh-space measurements of the sail board model (Scripts/inspect_prancha.py, inspect_straps.py). */
	UPROPERTY(EditAnywhere, Category = "Board|Rig") float DeckTopZ = 11.3f;
	UPROPERTY(EditAnywhere, Category = "Board|Rig") FVector MastFoot = FVector(-20.f, 0.f, 11.3f);
	UPROPERTY(EditAnywhere, Category = "Board|Rig") FVector HandFront = FVector(-8.f, -20.f, -12.f);   // Vela3 boom (mesh space), rider on the board's right   // on the Vela3 wishbone bar, rider side (fallback when no socket)
	UPROPERTY(EditAnywhere, Category = "Board|Rig") FVector HandBack = FVector(22.f, -16.5f, -14.f);
	UPROPERTY(EditAnywhere, Category = "Board|Rig") FVector StrapFront = FVector(-4.f, 12.f, 11.3f);   // Casco2 mesh space: front foot
	UPROPERTY(EditAnywhere, Category = "Board|Rig") FVector StrapBack = FVector(36.f, 24.f, 11.3f);    // back foot, slightly wider stance
	UPROPERTY(EditAnywhere, Category = "Board|Rig") float MaxSailAngle = 38.f;
	/** -1 mirrors the sail so its grip faces the rider. */
	UPROPERTY(EditAnywhere, Category = "Board|Rig") float SailMirror = 1.f;
	float SailK = 1.f;
	UPROPERTY(EditAnywhere, Category = "Board|Rig") float SailHeight = 250.f;
	UPROPERTY(EditAnywhere, Category = "Board|Rig") float HandSpan = 50.f;
	UPROPERTY(EditAnywhere, Category = "Board|Rider Pose") bool bUseRigSockets = false;   // optional socket override for the boom and feet
	/** Draws the hand (green) and foot (blue) grip points so they can be moved live in the Details panel. */
	UPROPERTY(EditAnywhere, Category = "Board|Rider Pose") bool bShowGripPoints = false;
	UPROPERTY(Replicated) float SailAngle = 0.f;
	UPROPERTY(Transient) TObjectPtr<class UMaterialInstanceDynamic> SailMat;

	/** World positions of the rider's holds: 0 = front, 1 = back. Hands are on the sail (they swing with it). */
	FVector HandHold(int32 i) const;
	/** Two relaxed neutral grips on the mast, blending the back hand to the boom as the board powers up. */
	FVector MastHandHold(int32 i) const;
	FVector FootHold(int32 i) const;
	/** Socket rotation for hand i (Mao_Esq/Mao_Dir on the sail mesh) / foot i (Pe_Esq/Pe_Dir on the hull); false if the socket is missing. */
	bool HandSocketRot(int32 i, FQuat& Out) const;
	/** Which side of the board the rider stands on: the side of the hand holds (+1 = actor +Y, -1 = actor -Y). */
	float RiderSideSign() const;
	bool FootSocketRot(int32 i, FQuat& Out) const;
	UPROPERTY(EditAnywhere, Category = "Board") float PitchRate = 55.f;
	UPROPERTY(EditAnywhere, Category = "Board|Rider Pose") float RiderLean = 18.f;   // torso counter-lean; the capsule stays upright
	UPROPERTY(EditAnywhere, Category = "Board|Rider Pose") float RiderYaw = 0.f;   // faces the bow, sail at his side
	UPROPERTY(EditAnywhere, Category = "Board|Wind") float WindLean = 5.f;   // light wind pressure banks the board to its left
	UPROPERTY(EditAnywhere, Category = "Board|Wind") float WindDriftSpeed = 18.f;   // subtle lateral push, cm/s
	/** Rider grip/foot targets in board-local centimetres; these are the positions the procedural pose reads. */
	UPROPERTY(EditAnywhere, Category = "Board|Rider Pose") FVector GripFront = FVector(20.f, 8.f, 112.f);
	UPROPERTY(EditAnywhere, Category = "Board|Rider Pose") FVector GripBack = FVector(26.f, 8.f, 132.f);
	UPROPERTY(EditAnywhere, Category = "Board|Rider Pose") FVector FootFront = FVector(5.f, 15.f, 0.f);
	UPROPERTY(EditAnywhere, Category = "Board|Rider Pose") FVector FootBack = FVector(-43.f, 29.f, 0.f);
	UPROPERTY(EditAnywhere, Category = "Board|Rider Pose", meta = (ClampMin = "0.0")) float RiderHipHeight = 80.f;
	UPROPERTY(EditAnywhere, Category = "Board|Rider Pose") float RiderHipHeightAtSpeed = 4.f;
	UPROPERTY(EditAnywhere, Category = "Board|Rider Pose") float RiderHipHeightAtTurn = 2.f;
	UPROPERTY(EditAnywhere, Category = "Board|Rider Pose") float RiderHipForwardOffset = -8.f;
	UPROPERTY(EditAnywhere, Category = "Board|Rider Pose") float RiderHipForwardAtTurn = 10.f;
	UPROPERTY(EditAnywhere, Category = "Board|Rider Pose") float RiderHipSideOffset = 6.f;
	UPROPERTY(EditAnywhere, Category = "Board|Rider Pose") float RiderHipSideAtSpeed = 10.f;
	UPROPERTY(EditAnywhere, Category = "Board|Rider Pose") float RiderHipSideAtTurn = 6.f;
	UPROPERTY(EditAnywhere, Category = "Board|Rider Pose") float RiderLeanAtSpeed = 6.f;
	UPROPERTY(EditAnywhere, Category = "Board|Rider Pose") float RiderLeanAtTurn = 4.f;
	UPROPERTY(EditAnywhere, Category = "Board|Rider Pose") float RiderBankCounter = 1.2f;
	UPROPERTY(EditAnywhere, Category = "Board|Rider Pose") float RiderCounterLean = 12.f;
	UPROPERTY(EditAnywhere, Category = "Board|Rider Pose") float RiderCounterLeanAtTurn = 4.f;
	UPROPERTY(EditAnywhere, Category = "Board|Rider Pose") float RiderKneeSpread = 0.16f;
	UPROPERTY(EditAnywhere, Category = "Board|Rider Pose") float RiderKneeForward = 0.16f;
	UPROPERTY(EditAnywhere, Category = "Board|Rider Pose") float RiderKneeUp = 0.10f;
	UPROPERTY(EditAnywhere, Category = "Board|Rider Pose") float RiderKneeReach = 100.f;
	UPROPERTY(EditAnywhere, Category = "Board|Rider Pose") float RiderAnkleHeight = 9.f;
	UPROPERTY(EditAnywhere, Category = "Board|Rider Pose") float RiderToeIn = 0.20f;
	UPROPERTY(EditAnywhere, Category = "Board") float ClimbSpeed = 900.f;
	UPROPERTY(EditAnywhere, Category = "Board") float StallSpeed = 900.f;
	UPROPERTY(EditAnywhere, Category = "Board") float CruiseSpeed = 3200.f;
	UPROPERTY(EditAnywhere, Category = "Board") float BoostSpeed = 6500.f;
	UPROPERTY(EditAnywhere, Category = "Board") float TurnRate = 90.f;
	UPROPERTY(EditAnywhere, Category = "Board") float HopSpeed = 900.f;
	/** Third-person chase camera; scrolling below FirstPersonDistance blends to the rider's eyes. */
	UPROPERTY(EditAnywhere, Category = "Board|Camera") float MinCameraDistance = 0.f;
	UPROPERTY(EditAnywhere, Category = "Board|Camera") float MaxCameraDistance = 1800.f;
	UPROPERTY(EditAnywhere, Category = "Board|Camera") float CameraZoomStep = 140.f;
	UPROPERTY(EditAnywhere, Category = "Board|Camera") float FirstPersonDistance = 180.f;
	UPROPERTY(EditAnywhere, Category = "Board|Camera") float CameraZoomInterpSpeed = 9.f;
	UPROPERTY(EditAnywhere, Category = "Board|Camera") float CameraLookSensitivity = 0.08f;
	UPROPERTY(EditAnywhere, Category = "Board|Camera") float GamepadLookRate = 150.f;

	UPROPERTY(Replicated, BlueprintReadOnly) TObjectPtr<AStarFallCharacter> Rider;
	UPROPERTY(Replicated) float Speed = 0.f;

	/** Server: put the character on the board and hand its controller over. */
	bool Mount(AStarFallCharacter* Who);
	/** Server: step off (the board goes back into the captain's pack). */
	void Dismount();
	/** Test hook for unattended captures: hold these keys. */
	void DebugControls(FVector2D InMove, bool bInBoost, float InClimb = 0.f) { MoveIn = InMove; bBoost = bInBoost; ClimbIn = InClimb; bDebugHold = true; DebugView(); }
	void DebugView();
	bool bDebugHold = false;
	float DebugTime = 0.f;

protected:
	virtual void BeginPlay() override;
	void FitDeck();
	void BuildInput();
	void UpdateCamera(float DeltaSeconds);
	void OnMove(const FInputActionValue& V);
	void OnSteer(const FInputActionValue& V);
	void OnGamepadLook(const FInputActionValue& V);
	void OnClimb(const FInputActionValue& V);
	void OnZoom(const FInputActionValue& V);
	void OnHop();
	void OnBoost(const FInputActionValue& V);
	void OnLeave();

	UFUNCTION(Server, Unreliable) void ServerControls(FVector2D InMove, float InClimb, bool bInBoost);
	UFUNCTION(Server, Reliable) void ServerHop();
	UFUNCTION(Server, Reliable) void ServerLeave();

	UPROPERTY(Transient) TObjectPtr<UInputMappingContext> Mapping;
	UPROPERTY(Transient) TObjectPtr<UInputAction> MoveAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> SteerAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> GamepadLookAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> ZoomAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> HopAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> ClimbAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> BoostAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> LeaveAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> CamActions[4];
	void SetCamView(int32 V);   // 0 behind, 1 front, 2 left, 3 right (keys 1-4)
	void OnCam1() { SetCamView(0); } void OnCam2() { SetCamView(1); } void OnCam3() { SetCamView(2); } void OnCam4() { SetCamView(3); }

	FVector2D MoveIn = FVector2D::ZeroVector;   // x = strafe/carve keys, y = pump/brake
	float ClimbIn = 0.f;
	bool bBoost = false;
	float VerticalSpeed = 0.f;
	float Lean = 0.f;
	float DesiredCameraDistance = 680.f;
	float CameraYaw = -35.f;
	float CameraPitch = -10.f;
	float FirstPersonBlend = 0.f;
	bool bLocalFirstPersonHidden = false;
};
