#pragma once

#include "CoreMinimal.h"
#include "GameFramework/Actor.h"
#include "StarFallPlayground.generated.h"

class USceneComponent;
class UStaticMesh;
class UStaticMeshComponent;

/** Runtime obstacle course and imported-mesh gallery for L_BoardPlayground. */
UCLASS()
class STARFALL_API AStarFallPlayground : public AActor
{
	GENERATED_BODY()
public:
	AStarFallPlayground();

protected:
	virtual void BeginPlay() override;

private:
	UPROPERTY() TObjectPtr<USceneComponent> SceneRoot;
	UPROPERTY(Transient) TObjectPtr<UStaticMesh> CubeMesh;
	UPROPERTY(Transient) TObjectPtr<UStaticMesh> CylinderMesh;
	UStaticMeshComponent* AddStatic(UStaticMesh* Mesh, FName Name, const FVector& Position, const FVector& Scale, const FRotator& Rotation, bool bBlock);
	void AddLabel(const FString& Label, const FVector& Position, float Size = 30.f);
	void BuildObstacles();
	void BuildGallery();
};
