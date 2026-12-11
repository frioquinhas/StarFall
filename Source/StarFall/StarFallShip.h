#pragma once

#include "CoreMinimal.h"
#include "GameFramework/Pawn.h"
#include "InputActionValue.h"
#include "StarFallShip.generated.h"

class UBoxComponent;
class UStaticMeshComponent;
class USpringArmComponent;
class UCameraComponent;
class UInputMappingContext;
class UInputAction;
class AStarFallCharacter;

/**
 * A pilotable sail-ship. Arcade "sailing in the sky" flight: throttle sets a cruising speed, the ship
 * turns toward where the pilot steers and banks into turns. Server-authoritative: the pilot's client
 * sends its controls, the server moves the ship (swept) and movement replicates.
 * Docked and empty it just hangs where it is moored. A character boards with the interact key.
 */
UCLASS()
class STARFALL_API AStarFallShip : public APawn
{
	GENERATED_BODY()
public:
	AStarFallShip();

	virtual void Tick(float DeltaSeconds) override;
	virtual void SetupPlayerInputComponent(UInputComponent* PlayerInputComponent) override;
	virtual void PawnClientRestart() override;
	virtual void GetLifetimeReplicatedProps(TArray<FLifetimeProperty>& OutLifetimeProps) const override;

	UPROPERTY(VisibleAnywhere, BlueprintReadOnly) TObjectPtr<UBoxComponent> Body;
	UPROPERTY(VisibleAnywhere, BlueprintReadOnly) TObjectPtr<UStaticMeshComponent> Hull;
	UPROPERTY(VisibleAnywhere, BlueprintReadOnly) TObjectPtr<USpringArmComponent> CameraBoom;
	UPROPERTY(VisibleAnywhere, BlueprintReadOnly) TObjectPtr<UCameraComponent> Camera;

	/** Longest dimension the hull model is fitted to, cm. */
	UPROPERTY(EditAnywhere, Category = "Ship") float FitLength = 6200.f;
	/** Yaw turning the imported model so its bow points along the actor's +X. */
	UPROPERTY(EditAnywhere, Category = "Ship") float HullYawOffset = -90.f;
	UPROPERTY(EditAnywhere, Category = "Ship") FText ShipName = NSLOCTEXT("StarFall", "DefaultShip", "Galeão");

	UPROPERTY(EditAnywhere, Category = "Flight") float CruiseSpeed = 4500.f;   // cm/s at full throttle
	UPROPERTY(EditAnywhere, Category = "Flight") float BoostSpeed = 12000.f;
	UPROPERTY(EditAnywhere, Category = "Flight") float Acceleration = 1800.f;
	UPROPERTY(EditAnywhere, Category = "Flight") float TurnRate = 28.f;        // deg/s yaw
	UPROPERTY(EditAnywhere, Category = "Flight") float PitchRate = 18.f;
	UPROPERTY(EditAnywhere, Category = "Flight") float ClimbSpeed = 1500.f;
	UPROPERTY(EditAnywhere, Category = "Flight") float MaxBank = 22.f;

	UPROPERTY(ReplicatedUsing = OnRep_Hull, BlueprintReadOnly, Category = "Ship") float HullIntegrity = 100.f;
	UFUNCTION() void OnRep_Hull() {}

	/** Who is at the helm (hidden and carried aboard while flying). */
	UPROPERTY(Replicated, BlueprintReadOnly, Category = "Ship") TObjectPtr<AStarFallCharacter> Pilot;

	/** Server: put this character at the helm and hand its controller the ship. */
	bool Board(AStarFallCharacter* Who);
	/** Server: step the pilot off, beside the hull, and give the controller back the character. */
	void Disembark();

	/** Test hook for unattended captures: hold these controls. */
	void DebugControls(float InThrottle, FVector2D InSteer) { ThrottleInput = InThrottle; DebugSteer = InSteer; bDebugHold = true; }
	float GetSpeed() const { return Speed; }
	float GetThrottle() const { return Throttle; }

protected:
	virtual void BeginPlay() override;

	void FitHull();
	void BuildInput();
	void OnThrottle(const FInputActionValue& V);
	void OnSteer(const FInputActionValue& V);
	void OnClimb(const FInputActionValue& V);
	void OnBoost(const FInputActionValue& V);
	void OnLeave();
	void SendControls();

	UFUNCTION(Server, Unreliable) void ServerSetControls(float InThrottle, FVector2D InSteer, float InClimb, bool bInBoost);
	UFUNCTION(Server, Reliable) void ServerLeave();

	UPROPERTY(Transient) TObjectPtr<UInputMappingContext> Mapping;
	UPROPERTY(Transient) TObjectPtr<UInputAction> ThrottleAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> SteerAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> ClimbAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> BoostAction;
	UPROPERTY(Transient) TObjectPtr<UInputAction> LeaveAction;

	// controls (authoritative copy lives on the server)
	float Throttle = 0.f;     // -0.3 .. 1, held as a lever: W/S nudge it
	FVector2D Steer = FVector2D::ZeroVector;   // x = yaw, y = pitch
	float Climb = 0.f;
	bool bBoost = false;
	float ThrottleInput = 0.f;

	UPROPERTY(Replicated) float Speed = 0.f;
	UPROPERTY(VisibleAnywhere) TObjectPtr<class UStarFallThrusters> Thrusters;
	float Bank = 0.f;
	bool bDebugHold = false;
	FVector2D DebugSteer = FVector2D::ZeroVector;
};
