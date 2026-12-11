#include "StarFallBlasterBolt.h"
#include "Components/PointLightComponent.h"
#include "Components/StaticMeshComponent.h"
#include "Materials/MaterialInstanceDynamic.h"
#include "UObject/ConstructorHelpers.h"

AStarFallBlasterBolt::AStarFallBlasterBolt()
{
	PrimaryActorTick.bCanEverTick = true;
	RootComponent = CreateDefaultSubobject<USceneComponent>(TEXT("Origin"));
	static ConstructorHelpers::FObjectFinder<UStaticMesh> Sphere(TEXT("/Engine/BasicShapes/Sphere"));
	static ConstructorHelpers::FObjectFinder<UMaterialInterface> Glow(TEXT("/Game/StarFall/Weapons/FX/M_BlasterGlow"));
	Core = CreateDefaultSubobject<UStaticMeshComponent>(TEXT("Bolt"));
	Flash = CreateDefaultSubobject<UStaticMeshComponent>(TEXT("Flash"));
	for (UStaticMeshComponent* Part : {Core.Get(), Flash.Get()})
	{
		Part->SetupAttachment(RootComponent);
		Part->SetStaticMesh(Sphere.Object);
		Part->SetMaterial(0, Glow.Object);
		Part->SetCollisionEnabled(ECollisionEnabled::NoCollision);
		Part->SetCastShadow(false);
	}
	Light = CreateDefaultSubobject<UPointLightComponent>(TEXT("FlashLight"));
	Light->SetupAttachment(Flash);
	Light->SetLightColor(FLinearColor(1.f, .09f, .025f));
	Light->SetAttenuationRadius(115.f);
	Light->SetCastShadows(false);
}

void AStarFallBlasterBolt::Launch(const FVector& End, bool bHit)
{
	Origin = GetActorLocation();
	(End - Origin).ToDirectionAndLength(Direction, Distance);
	bImpact = bHit;
	Core->SetWorldRotation(Direction.Rotation());
	if (auto* Material = Core->CreateDynamicMaterialInstance(0))
		Material->SetVectorParameterValue(TEXT("Glow"), FLinearColor(52.f, 3.2f, .8f));
	Flash->SetWorldScale3D(FVector(.085f));
	Light->SetIntensity(1300.f);
	Tick(0.f);
}

void AStarFallBlasterBolt::Tick(float DeltaSeconds)
{
	Super::Tick(DeltaSeconds);
	Age += DeltaSeconds;
	constexpr float Speed = 9000.f;
	const float Travel = Age * Speed;
	const float Head = FMath::Min(Distance, Travel + 12.f);
	const float Tail = FMath::Clamp(Travel - 55.f, 0.f, Distance);
	Core->SetWorldLocation(Origin + Direction * ((Head + Tail) * .5f));
	Core->SetWorldScale3D(FVector((Head - Tail) * .01f, .025f, .025f));
	const bool bAtImpact = bImpact && Head >= Distance;
	const float FlashAge = bAtImpact ? FMath::Max(0.f, Age - Distance / Speed) : Age;
	Flash->SetVisibility(FlashAge < .065f);
	Flash->SetWorldLocation(bAtImpact ? Origin + Direction * (Distance - 1.f) : Origin);
	Flash->SetWorldScale3D(FVector(.085f * FMath::Max(.05f, 1.f - FlashAge / .065f)));
	Light->SetIntensity(1300.f * FMath::Max(0.f, 1.f - FlashAge / .065f));
	if (Age > Distance / Speed + .07f) Destroy();
}
