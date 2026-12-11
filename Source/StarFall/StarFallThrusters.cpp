#include "StarFallThrusters.h"
#include "Components/StaticMeshComponent.h"
#include "Components/PointLightComponent.h"
#include "Engine/StaticMesh.h"
#include "Materials/MaterialInterface.h"
#include "Materials/MaterialInstanceDynamic.h"

UStarFallThrusters::UStarFallThrusters() {}

void UStarFallThrusters::Build(UStaticMeshComponent* Model)
{
	if (!Model || Plumes.Num()) return;
	UStaticMesh* Cone = LoadObject<UStaticMesh>(nullptr, TEXT("/Engine/BasicShapes/Cone.Cone"));
	UMaterialInterface* Base = LoadObject<UMaterialInterface>(nullptr, TEXT("/Game/StarFall/Materials/M_Thrust.M_Thrust"));
	if (Base) Mat = UMaterialInstanceDynamic::Create(Base, this);
	const FTransform MT = Model->GetComponentTransform();
	RadiusWorld = NozzleRadius * MT.GetMaximumAxisScale();
	const FVector Dir = MT.TransformVectorNoScale(ExhaustDir.GetSafeNormal());
	DirRel = GetComponentTransform().InverseTransformVectorNoScale(Dir);
	for (const FVector& N : Nozzles)
	{
		const FVector W = MT.TransformPosition(N);
		// cone apex is +Z; point it down the exhaust, base on the nozzle
		UStaticMeshComponent* P = NewObject<UStaticMeshComponent>(GetOwner());
		P->SetStaticMesh(Cone);
		if (Mat) P->SetMaterial(0, Mat);
		P->SetCollisionEnabled(ECollisionEnabled::NoCollision);
		P->SetCastShadow(false);
		P->SetupAttachment(this);
		P->RegisterComponent();
		P->SetWorldRotation(FRotationMatrix::MakeFromZ(Dir).Rotator());
		Plumes.Add(P);
		BaseRel.Add(GetComponentTransform().InverseTransformPosition(W));

		UPointLightComponent* L = NewObject<UPointLightComponent>(GetOwner());
		L->SetupAttachment(this);
		L->RegisterComponent();
		L->SetWorldLocation(W + Dir * RadiusWorld * 1.5f);
		L->SetIntensityUnits(ELightUnits::Candelas);
		L->SetLightColor(Colour);
		L->SetAttenuationRadius(RadiusWorld * 14.f);
		L->SetCastShadows(false);
		Lights.Add(L);
	}
	SetPower(0.f);
}

void UStarFallThrusters::SetPower(float Power01)
{
	Smoothed = FMath::FInterpTo(Smoothed, FMath::Clamp(Power01, 0.f, 1.f), GetWorld() ? GetWorld()->GetDeltaSeconds() : 0.f, 5.f);
	const float P = Smoothed;
	// engine-cone is 100 cm tall, 50 cm radius, pivot at its centre: offset it so the base sits on the nozzle
	const float Len = RadiusWorld * (1.2f + 6.f * P);
	const float R = RadiusWorld * 0.9f / 50.f;
	for (int32 i = 0; i < Plumes.Num(); ++i)
	{
		Plumes[i]->SetVisibility(P > 0.02f);
		Plumes[i]->SetWorldScale3D(FVector(R, R, Len / 100.f));
		Plumes[i]->SetRelativeLocation(BaseRel[i] + DirRel * Len * 0.5f);   // base on the nozzle, apex trailing
	}
	if (Mat) Mat->SetVectorParameterValue(TEXT("Colour"), Colour * (0.4f + 2.2f * P));
	for (UPointLightComponent* L : Lights) L->SetIntensity(P > 0.02f ? LightCandela * (0.2f + P) : 0.f);
}
