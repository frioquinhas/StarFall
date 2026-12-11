#include "StarFallPlayground.h"
#include "Components/SceneComponent.h"
#include "Components/StaticMeshComponent.h"
#include "Components/SkeletalMeshComponent.h"
#include "Components/TextRenderComponent.h"
#include "Engine/StaticMesh.h"
#include "Engine/SkeletalMesh.h"
#include "Engine/AssetManager.h"
#include "AssetRegistry/AssetRegistryModule.h"
#include "Modules/ModuleManager.h"
#include "Engine/World.h"
#include "EngineUtils.h"
#include "UObject/ConstructorHelpers.h"

AStarFallPlayground::AStarFallPlayground()
{
	PrimaryActorTick.bCanEverTick = false;
	SceneRoot = CreateDefaultSubobject<USceneComponent>(TEXT("SceneRoot"));
	RootComponent = SceneRoot;
	static ConstructorHelpers::FObjectFinder<UStaticMesh> Cube(TEXT("/Engine/BasicShapes/Cube.Cube"));
	static ConstructorHelpers::FObjectFinder<UStaticMesh> Cylinder(TEXT("/Engine/BasicShapes/Cylinder.Cylinder"));
	if (Cube.Succeeded()) CubeMesh = Cube.Object;
	if (Cylinder.Succeeded()) CylinderMesh = Cylinder.Object;
}

void AStarFallPlayground::BeginPlay()
{
	Super::BeginPlay();
	BuildObstacles();
	BuildGallery();
}

UStaticMeshComponent* AStarFallPlayground::AddStatic(UStaticMesh* Mesh, FName Name, const FVector& Position, const FVector& Scale, const FRotator& Rotation, bool bBlock)
{
	if (!Mesh) return nullptr;
	UStaticMeshComponent* C = NewObject<UStaticMeshComponent>(this, MakeUniqueObjectName(this, UStaticMeshComponent::StaticClass(), Name));
	C->SetStaticMesh(Mesh);
	C->SetupAttachment(SceneRoot);
	C->SetRelativeLocation(Position);
	C->SetRelativeRotation(Rotation);
	C->SetRelativeScale3D(Scale);
	C->SetCollisionEnabled(bBlock ? ECollisionEnabled::QueryAndPhysics : ECollisionEnabled::NoCollision);
	C->SetCollisionProfileName(bBlock ? TEXT("BlockAll") : TEXT("NoCollision"));
	C->SetCastShadow(true);
	AddInstanceComponent(C);
	C->RegisterComponent();
	return C;
}

void AStarFallPlayground::AddLabel(const FString& Label, const FVector& Position, float Size)
{
	UTextRenderComponent* T = NewObject<UTextRenderComponent>(this);
	T->SetupAttachment(SceneRoot);
	T->SetRelativeLocation(Position);
	T->SetText(FText::FromString(Label));
	T->SetHorizontalAlignment(EHTA_Center);
	T->SetVerticalAlignment(EVRTA_TextCenter);
	T->SetWorldSize(Size);
	T->SetTextRenderColor(FColor(255, 220, 150));
	T->SetHorizontalAlignment(EHTA_Center);
	AddInstanceComponent(T);
	T->RegisterComponent();
}

void AStarFallPlayground::BuildObstacles()
{
	if (!CubeMesh) return;
	// Large, flat training pad; engine cube is 100 cm on each side.
	AddStatic(CubeMesh, TEXT("ParkourFloor"), FVector(1700.f, 0.f, -55.f), FVector(80.f, 18.f, 1.f), FRotator::ZeroRotator, true);
	AddLabel(TEXT("STARFALL  |  PARKOUR + COMBAT COURSE"), FVector(1700.f, 0.f, 18.f), 48.f);

	// Low hurdle and staggered crates teach vault timing and jump clearance.
	AddStatic(CubeMesh, TEXT("LowVault"), FVector(450.f, 0.f, 34.f), FVector(0.65f, 10.f, 0.68f), FRotator::ZeroRotator, true);
	AddLabel(TEXT("SPACE  |  SALTO / VAULT"), FVector(450.f, 650.f, 80.f));
	AddStatic(CubeMesh, TEXT("CrateLowA"), FVector(760.f, -270.f, 42.f), FVector(0.8f, 0.8f, 0.84f), FRotator::ZeroRotator, true);
	AddStatic(CubeMesh, TEXT("CrateLowB"), FVector(760.f, 270.f, 42.f), FVector(0.8f, 0.8f, 0.84f), FRotator::ZeroRotator, true);
	AddStatic(CubeMesh, TEXT("CrateTopA"), FVector(760.f, -270.f, 125.f), FVector(0.8f, 0.8f, 0.82f), FRotator::ZeroRotator, true);

	// Inclined ramp and three step heights provide a readable approach to climbing.
	AddStatic(CubeMesh, TEXT("ParkourRamp"), FVector(1120.f, 650.f, 45.f), FVector(2.6f, 8.f, 0.42f), FRotator(14.f, 0.f, 0.f), true);
	for (int32 I = 0; I < 3; ++I)
		AddStatic(CubeMesh, *FString::Printf(TEXT("TrainingStep_%d"), I), FVector(1530.f + I * 95.f, -480.f, 18.f + I * 35.f), FVector(0.95f, 3.8f, 0.36f + I * 0.35f), FRotator::ZeroRotator, true);
	AddLabel(TEXT("STAIRS  |  ALTURAS DIFERENTES"), FVector(1620.f, -740.f, 160.f));

	// Medium vault wall and a high climb wall.
	AddStatic(CubeMesh, TEXT("VaultWall"), FVector(1940.f, 0.f, 70.f), FVector(0.7f, 9.f, 1.4f), FRotator::ZeroRotator, true);
	AddLabel(TEXT("VAULT  |  MURO MEDIO"), FVector(1940.f, 570.f, 150.f));
	AddStatic(CubeMesh, TEXT("ClimbWall"), FVector(2440.f, 0.f, 125.f), FVector(0.75f, 9.f, 2.5f), FRotator::ZeroRotator, true);
	AddLabel(TEXT("CLIMB  |  MURO ALTO"), FVector(2440.f, 570.f, 235.f));

	// Practice targets are deliberately separate from the model gallery and block laser traces.
	if (CylinderMesh)
	{
		for (int32 I = 0; I < 5; ++I)
		{
			const float Y = -500.f + I * 250.f;
			AddStatic(CylinderMesh, *FString::Printf(TEXT("LaserTarget_%d"), I), FVector(3050.f, Y, 110.f), FVector(0.45f, 0.45f, 1.2f), FRotator::ZeroRotator, true);
		}
		AddLabel(TEXT("LMB DISPARAR  |  RMB MIRAR  |  R RECARGAR"), FVector(3050.f, 850.f, 230.f));
	}
}

void AStarFallPlayground::BuildGallery()
{
	FAssetRegistryModule& RegistryModule = FModuleManager::LoadModuleChecked<FAssetRegistryModule>(TEXT("AssetRegistry"));
	TArray<FAssetData> Assets;
	RegistryModule.Get().GetAssetsByPath(FName(TEXT("/Game/StarFall/Meshes")), Assets, true);
	TArray<FAssetData> MeshAssets;
	const FTopLevelAssetPath StaticClassPath = UStaticMesh::StaticClass()->GetClassPathName();
	const FTopLevelAssetPath SkeletalClassPath = USkeletalMesh::StaticClass()->GetClassPathName();
	for (const FAssetData& A : Assets)
		if (A.AssetClassPath == StaticClassPath || A.AssetClassPath == SkeletalClassPath)
			MeshAssets.Add(A);
	MeshAssets.Sort([](const FAssetData& A, const FAssetData& B) { return A.AssetName.ToString() < B.AssetName.ToString(); });
	if (MeshAssets.IsEmpty()) return;

	constexpr int32 Columns = 12;
	constexpr float Spacing = 480.f;
	const int32 Rows = FMath::DivideAndRoundUp(MeshAssets.Num(), Columns);
	// Place the large collection to the side of the course so it stays out of the
	// forward camera view while remaining reachable through a dog-leg walkway.
	const float GalleryX = 5000.f;
	const float GalleryY = -40000.f;
	const float HalfW = (Columns * Spacing + 200.f) * 0.5f;
	const float HalfH = (Rows * Spacing + 200.f) * 0.5f;
	AddStatic(CubeMesh, TEXT("ModelGalleryFloor"), FVector(GalleryX + HalfW, GalleryY - HalfH, -55.f), FVector(HalfW / 50.f, HalfH / 50.f, 1.f), FRotator::ZeroRotator, true);

	// Connect the exhibit to the course with a short dog-leg walkway.
	constexpr float CourseEndX = 4400.f;
	constexpr float GalleryPathY = -10000.f;
	AddStatic(CubeMesh, TEXT("GalleryPathFromCourse"), FVector(CourseEndX, GalleryPathY * 0.5f, -30.f), FVector(6.f, FMath::Abs(GalleryPathY) / 100.f, 0.5f), FRotator::ZeroRotator, true);
	AddStatic(CubeMesh, TEXT("GalleryPathAlongsideCourse"), FVector((CourseEndX + GalleryX) * 0.5f, GalleryPathY, -30.f), FVector((GalleryX - CourseEndX) / 100.f, 6.f, 0.5f), FRotator::ZeroRotator, true);
	AddStatic(CubeMesh, TEXT("GalleryPathEntry"), FVector(GalleryX, (GalleryPathY + GalleryY) * 0.5f, -30.f), FVector(6.f, FMath::Abs(GalleryY - GalleryPathY) / 100.f, 0.5f), FRotator::ZeroRotator, true);
	AddLabel(FString::Printf(TEXT("MODELOTECA  |  %d MALHAS  |  ASSETS IMPORTADOS"), MeshAssets.Num()), FVector(GalleryX + HalfW, GalleryY + 100.f, 18.f), 48.f);

	for (int32 I = 0; I < MeshAssets.Num(); ++I)
	{
		const int32 Col = I % Columns;
		const int32 Row = I / Columns;
		const FVector Position(GalleryX + Col * Spacing, GalleryY - Row * Spacing, 0.f);
		const FString BaseName = MeshAssets[I].AssetName.ToString();
		float ModelHeight = 250.f;
		constexpr float ModelBase = 25.f;
		AddStatic(CubeMesh, *FString::Printf(TEXT("Pedestal_%04d"), I), Position + FVector(0.f, 0.f, 12.f), FVector(3.1f, 3.1f, 0.24f), FRotator::ZeroRotator, true);

		if (MeshAssets[I].AssetClassPath == StaticClassPath)
		{
			UStaticMesh* Mesh = Cast<UStaticMesh>(MeshAssets[I].GetAsset());
			if (!Mesh) continue;
			UStaticMeshComponent* C = AddStatic(Mesh, *FString::Printf(TEXT("GalleryStatic_%04d"), I), Position + FVector(0.f, 0.f, 38.f), FVector::OneVector, FRotator::ZeroRotator, false);
			const FVector Extent = Mesh->GetBounds().BoxExtent;
			const float MaxDimension = FMath::Max3(Extent.X, Extent.Y, Extent.Z) * 2.f;
			const float Scale = MaxDimension > 1.f ? FMath::Clamp(250.f / MaxDimension, 0.002f, 4.f) : 1.f;
			ModelHeight = Extent.Z * 2.f * Scale;
			C->SetRelativeScale3D(FVector(Scale));
			const FBoxSphereBounds Bounds = Mesh->GetBounds();
			C->SetRelativeLocation(Position + FVector(0.f, 0.f, ModelBase - (Bounds.Origin.Z - Bounds.BoxExtent.Z) * Scale));
		}
		else
		{
			USkeletalMesh* Mesh = Cast<USkeletalMesh>(MeshAssets[I].GetAsset());
			if (!Mesh) continue;
			USkeletalMeshComponent* C = NewObject<USkeletalMeshComponent>(this, MakeUniqueObjectName(this, USkeletalMeshComponent::StaticClass(), *FString::Printf(TEXT("GallerySkeletal_%04d"), I)));
			C->SetSkeletalMesh(Mesh);
			C->SetupAttachment(SceneRoot);
			C->SetCollisionEnabled(ECollisionEnabled::NoCollision);
			C->SetCastShadow(true);
			AddInstanceComponent(C);
			C->RegisterComponent();
			const FVector Extent = Mesh->GetBounds().BoxExtent;
			const float MaxDimension = FMath::Max3(Extent.X, Extent.Y, Extent.Z) * 2.f;
			const float Scale = MaxDimension > 1.f ? FMath::Clamp(250.f / MaxDimension, 0.002f, 4.f) : 1.f;
			ModelHeight = Extent.Z * 2.f * Scale;
			C->SetRelativeScale3D(FVector(Scale));
			const FBoxSphereBounds Bounds = Mesh->GetBounds();
			C->SetRelativeLocation(Position + FVector(0.f, 0.f, ModelBase - (Bounds.Origin.Z - Bounds.BoxExtent.Z) * Scale));
		}
		AddLabel(BaseName, Position + FVector(0.f, 0.f, ModelBase + ModelHeight + 40.f), 24.f);
	}
	UE_LOG(LogTemp, Display, TEXT("StarFall playground: %d static/skeletal mesh assets displayed."), MeshAssets.Num());
}
