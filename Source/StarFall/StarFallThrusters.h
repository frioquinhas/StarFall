#pragma once

#include "CoreMinimal.h"
#include "Components/SceneComponent.h"
#include "StarFallThrusters.generated.h"

class UStaticMeshComponent;
class UPointLightComponent;
class UMaterialInstanceDynamic;

/**
 * Engine exhaust that sits exactly on a model's nozzles: a glowing plume (stretched cone, additive) and a light
 * per nozzle. Nozzle points are given in the model's own mesh space (found by probing the mesh's rear vertices),
 * so they follow whatever scale / yaw the owner fits the model with.
 */
UCLASS(ClassGroup = (StarFall), meta = (BlueprintSpawnableComponent))
class STARFALL_API UStarFallThrusters : public USceneComponent
{
	GENERATED_BODY()
public:
	UStarFallThrusters();

	/** Nozzle centres in mesh space. */
	UPROPERTY(EditAnywhere, Category = "Thrusters") TArray<FVector> Nozzles;
	/** Nozzle radius in mesh space. */
	UPROPERTY(EditAnywhere, Category = "Thrusters") float NozzleRadius = 30.f;
	/** Mesh-space direction the exhaust blows (toward the stern). */
	UPROPERTY(EditAnywhere, Category = "Thrusters") FVector ExhaustDir = FVector(0, -1, 0);
	UPROPERTY(EditAnywhere, Category = "Thrusters") FLinearColor Colour = FLinearColor(1.f, 0.55f, 0.16f);   // golden solar fire
	UPROPERTY(EditAnywhere, Category = "Thrusters") float LightCandela = 120.f;

	/** Create the plumes on Model (call after the model is fitted). */
	void Build(UStaticMeshComponent* Model);
	/** 0 = idle pilot flame, 1 = full burn. */
	void SetPower(float Power01);

private:
	UPROPERTY() TArray<TObjectPtr<UStaticMeshComponent>> Plumes;
	UPROPERTY() TArray<TObjectPtr<UPointLightComponent>> Lights;
	UPROPERTY() TObjectPtr<UMaterialInstanceDynamic> Mat;
	TArray<FVector> BaseRel;   // nozzle centres relative to this component
	FVector DirRel = FVector(-1, 0, 0);
	float RadiusWorld = 30.f;
	float Smoothed = 0.f;
};
