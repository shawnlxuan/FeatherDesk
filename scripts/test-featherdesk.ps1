# Verify the scheduling, animation and memory changes on Windows x64.
[CmdletBinding()]
param([switch]$NoBuild)

$ErrorActionPreference = 'Stop'
$groups = @(
    'ArchitectureAntiMudGuardrailTests'
    'CapsuleDeferredHydrationContractTests'
    'CapsuleExpandedSizeIntegrityTests'
    'CapsuleResizeBehaviorTests'
    'CompactExpansionHoldCeilingContractTests'
    'CompactPresentationRefreshTests'
    'Feedback1240RegressionTests'
    'FeatherDeskBrandingTests'
    'FeatherWorkspaceTests'
    'LayoutWriteSyncTests'
    'TrayContextMenuResilienceTests'
    'SettingsIpcFacadeTests'
    'WidgetTopologyLayoutServiceTests'
    'WidgetElasticLayoutTests'
    'WidgetPositioningServiceTests'
    'WidgetPlacementPlannerTests'
    'DisplayTopologyGateTests'
    'DisplayTopologyTransitionCoordinatorTests'
    'DisplayTopologyRestorationContractTests'
    'DisplayPreviewLayoutTests'
    'DisplayPlacementResolverTests'
    'ElasticMinimumGateContractTests'
    'DesktopAutoOrganizationWatcher'
    'DesktopShortcutAutoUpdateTests'
    'DesktopShortcutAutoUpdateRollbackTests'
    'UpgradeFileVisibilityTests'
    'ExplorerMenuTests'
    'FileDisplaySettingsCoordinatorTests'
    'StorageMigrationAndFolderWatcherBurstTests'
    'AppUpdateServiceTests'
    'AppUpdateManifestMalformedFeedTests'
    'CustomWidgetRemoteCatalogAndOtaTests'
    'CustomWidgetCatalogSyncAndSandboxTests'
    'LocalizationResourceContractTests'
    'FeedbackServiceTests'
    'OnboardingExperienceTests'
    'DeskBoxDataPathIsolationTests'
    'SettingsAboutContactTests'
    'SettingsSearchChannelPolicyTests'
    'SettingsNoticeCardContractTests'
    'SettingsPersonalizationTests'
    'FluencyAndMemoryOptimizationTests'
    'HiddenWorkingSetTrimTrackerTests'
    'HostedContentSwapWarmupContractTests'
    'IconAndShortcutIntegrityRegressionTests'
    'ImmediateReclaimTimingPolicyTests'
    'LightweightRuntimeTests'
    'MemoryArchitectureLongTermTests'
    'NativeAotAndCapsuleHydrationOptimizationTests'
    'QuickRevealTrayRaisePolicyTests'
    'QuiescenceWorkingSetTrimTrackerTests'
    'TrayAnimationInterruptionCoordinatorTests'
    'TrayEfficiencyModeContractTests'
    'TrayToggle'
    'WidgetAnimation'
    'WidgetCapsule'
    'WidgetCompact'
    'WidgetDisplayTimingTests'
    'WidgetExpandedRestoreAndGroupCompactTests'
    'WidgetGroupCompactPositionRailContractTests'
    'WidgetGroupSwitchAnimationPolicyTests'
    'WidgetGroupTabMotionTests'
    'WidgetIconDeliveryTests'
    'WidgetManagerCapsuleArrangementConsistencyTests'
    'WidgetSlideBoundaryPolicyTests'
    'WidgetSurfacePromotionTransactionTests'
    'WidgetTrayAdaptiveMotionTests'
    'Windows10WidgetMotionContractTests'
)
$filter = ($groups | ForEach-Object { "FullyQualifiedName~$_" }) -join '|'
$previousRoot = $env:DOTNET_ROOT
$previousPath = $env:PATH
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    if (Test-Path -LiteralPath '.artifacts/dotnet404/dotnet.exe') {
        $env:DOTNET_ROOT = (Resolve-Path -LiteralPath '.artifacts/dotnet404').Path
        $env:PATH = "$env:DOTNET_ROOT;$previousPath"
    }

    $project = 'tests/DeskBox.Tests/DeskBox.Tests.csproj'
    if (-not $NoBuild) {
        dotnet restore DeskBox.sln -p:Platform=x64 --locked-mode
        if ($LASTEXITCODE -ne 0) { throw "Restore failed ($LASTEXITCODE)" }
        dotnet build $project -c Debug --no-restore -p:Platform=x64
        if ($LASTEXITCODE -ne 0) { throw "Build failed ($LASTEXITCODE)" }
    }
    dotnet test $project -c Debug --no-build --no-restore -p:Platform=x64 --filter $filter
    if ($LASTEXITCODE -ne 0) { throw "Regression tests failed ($LASTEXITCODE)" }
}
finally {
    $env:PATH = $previousPath
    $env:DOTNET_ROOT = $previousRoot
    Pop-Location
}
