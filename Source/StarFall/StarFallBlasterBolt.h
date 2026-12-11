#pragma once

#include "CoreMinimal.h"
#include "GameFramework/Actor.h"
#include "StarFallBlasterBolt.generated.h"

/** Short-lived local visual for the server-confirmed blaster trace. */
UCLASS()
class AStarFallBlasterBolt : public AActor
{
	GENERATED_BODY()
public:
	AStarFallBlasterBolt();
	void Launch(const FVector& End, bool bHit);
	virtual void Tick(float DeltaSeconds) override;
private:
	UPROPERTY() TObjectPtr<class UStaticMeshComponent> Core;
	UPROPERTY() TObjectPtr<class UStaticMeshComponent> Flash;
	UPROPERTY() TObjectPtr<class UPointLightComponent> Light;
	FVector Origin, Direction;
	float Distance = 0.f;
	float Age = 0.f;
	bool bImpact = false;
};
