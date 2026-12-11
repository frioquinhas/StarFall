// IntelliSense-only workaround for Unreal Engine 5.8 + Visual Studio.
//
// UE 5.8 declares zero-sized array template specializations in:
//   Misc/StaticAssertCompleteType.h
//   Traits/IsContiguousContainer.h
//
// MSVC accepts them, but the EDG parser used by IntelliSense reports
// "array size must be greater than zero" and then cascades into
// TUEStaticAssertTypeCheckerBase<error-type> / TIsContiguousContainer<error-type>.
//
// Both headers select a portable branch when __clang__ is defined. We include
// them once, before the real headers, with __clang__ defined, then undefine it.
// CoreTypes.h and the two standard headers are pre-included so no other code is
// parsed under __clang__. The rest of the translation unit stays in MSVC mode.
//
// This file is only referenced by Directory.Build.targets (NMakeForcedIncludes).
// UnrealBuildTool never sees it, so real builds are unaffected.
#pragma once

#include "CoreTypes.h"
#include <utility>
#include <initializer_list>

#define __clang__ 1
#include "Misc/StaticAssertCompleteType.h"
#include "Traits/IsContiguousContainer.h"
#undef __clang__
