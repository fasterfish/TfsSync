<#
.SYNOPSIS
    Autonomous overnight orchestrator for OpenCode (DeepSeek) executing TfsSync Phases 0..7.
.DESCRIPTION
    - Isolates work on a dedicated git branch (never touches main directly).
    - Runs one fresh `opencode run --auto` session per phase (minimal token usage).
    - Runs deterministic local gates (`dotnet format`, `dotnet build`, `dotnet test`) after each phase.
    - Performs bounded auto-fix retries if a gate fails, passing only compact error output.
    - Commits and optionally pushes each green phase to GitHub.
.EXAMPLE
    ./scripts/run-overnight.ps1 -Model "deepseek/deepseek-chat" -StartPhase 0 -EndPhase 7 -Push
#>
[CmdletBinding()]
param(
    [string]$Model = $(if ($env:OPENCODE_MODEL) { $env:OPENCODE_MODEL } else { "deepseek/deepseek-chat" }),
    [string]$Branch = "auto/overnight-mvp",
    [int]$StartPhase = 0,
    [int]$EndPhase = 7,
    [int]$MaxFixRetries = 2,
    [switch]$Push,
    [switch]$RunLiveIntegrationTests
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

# --- Setup logging ---
New-Item -ItemType Directory -Path "logs" -Force | Out-Null
$timestamp = Get-Date -Format "yyyyMMdd-HHmmss"
$logFile = "logs/overnight-$timestamp.log"

function Write-Log([string]$Message) {
    $line = "[$(Get-Date -Format 'HH:mm:ss')] $Message"
    Write-Host $line
    Add-Content -Path $logFile -Value $line -Encoding UTF8
}

# --- Preflight checks ---
foreach ($cmd in @("git", "dotnet", "opencode")) {
    if (-not (Get-Command $cmd -ErrorAction SilentlyContinue)) {
        throw "Required command '$cmd' not found in PATH."
    }
}

if (-not (Test-Path ".git")) {
    throw "Not a git repository. Run 'git init', add your GitHub remote, and make an initial commit first."
}

# Ensure isolated branch
$currentBranch = (git rev-parse --abbrev-ref HEAD).Trim()
if ($currentBranch -ne $Branch) {
    $branchExists = git branch --list $Branch
    if ($branchExists) {
        git checkout $Branch | Out-Null
    } else {
        git checkout -b $Branch | Out-Null
    }
    Write-Log "Switched to branch '$Branch'."
}

# --- Phase definitions ---
$phases = @(
    @{ Id = 0; Title = "chore(tooling): phase 0 solution, CPM, analyzers and linting"; Skills = "dotnet10-standards" },
    @{ Id = 1; Title = "feat(domain): phase 1 core domain models and architecture tests"; Skills = "dotnet10-standards, testing-and-arch" },
    @{ Id = 2; Title = "feat(presets): phase 2 ADR-0001 and cascading YAML preset engine"; Skills = "design-adr, dotnet10-standards, testing-and-arch" },
    @{ Id = 3; Title = "feat(markdown): phase 3 ADR-0002 and TFS HTML canonicalizer"; Skills = "design-adr, dotnet10-standards, tfs-rest-and-html, testing-and-arch" },
    @{ Id = 4; Title = "feat(tfs): phase 4 ADR-0003 and Server/Cloud REST client"; Skills = "design-adr, dotnet10-standards, tfs-rest-and-html, testing-and-arch" },
    @{ Id = 5; Title = "feat(cli): phase 5 sync planner, executor and Spectre.Console CLI"; Skills = "dotnet10-standards, testing-and-arch" },
    @{ Id = 6; Title = "ci(release): phase 6 ADR-0004, Win/Lin Docker, CI, Release and docs"; Skills = "design-adr, docker-cross-os, git-and-release" },
    @{ Id = 7; Title = "test(e2e): phase 7 Azure DevOps Services cloud integration tests"; Skills = "testing-and-arch, tfs-rest-and-html" }
)

function Invoke-QualityGates([bool]$IncludeLive) {
    $errors = @()

    Write-Log "Gate: dotnet restore TfsSync.slnx"
    $out = dotnet restore TfsSync.slnx 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) { $errors += "RESTORE FAILED:`n$out"; return $errors }

    Write-Log "Gate: dotnet format TfsSync.slnx --verify-no-changes"
    $out = dotnet format TfsSync.slnx --verify-no-changes 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) { $errors += "FORMAT FAILED:`n$out" }

    Write-Log "Gate: dotnet build TfsSync.slnx -c Release --no-restore"
    $out = dotnet build TfsSync.slnx -c Release --no-restore 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) { $errors += "BUILD FAILED:`n$out"; return $errors }

    $filter = if ($IncludeLive) { "" } else { "Category!=Integration" }
    Write-Log "Gate: dotnet test --solution TfsSync.slnx -c Release --no-build (filter='$filter')"
    if ($filter) {
        $out = dotnet test --solution TfsSync.slnx -c Release --no-build --filter $filter 2>&1 | Out-String
    } else {
        $out = dotnet test --solution TfsSync.slnx -c Release --no-build 2>&1 | Out-String
    }
    if ($LASTEXITCODE -ne 0) { $errors += "TEST FAILED:`n$out" }

    return $errors
}

function Invoke-OpenCode([string]$Prompt) {
    Write-Log "Invoking opencode (model: $Model)..."
    $output = opencode run --auto -m $Model $Prompt 2>&1 | Out-String
    Add-Content -Path $logFile -Value $output -Encoding UTF8
    return $LASTEXITCODE
}

# --- Main overnight loop ---
foreach ($phase in $phases) {
    if ($phase.Id -lt $StartPhase -or $phase.Id -gt $EndPhase) { continue }

    Write-Log "============================================================"
    Write-Log "STARTING PHASE $($phase.Id): $($phase.Title)"
    Write-Log "============================================================"

    $prompt = @"
[MODE: AUTONOMOUS]
Execute ONLY Phase $($phase.Id) from docs/PLAN.md.
1. Read docs/PROGRESS.md, docs/PLAN.md (Phase $($phase.Id) only), docs/SPEC.md (only relevant section), and skills: $($phase.Skills).
2. If Phase $($phase.Id) has [ADR-REQUIRED], write the ADR in docs/adr/ with Status: Accepted (Autonomous - Pending Review), then implement strictly per that ADR.
3. Ensure zero warnings (TreatWarningsAsErrors), clean formatting (dotnet format), unit + arch tests.
4. Update checkboxes in docs/PLAN.md and concise handoff in docs/PROGRESS.md.
5. Do NOT run git commit or git push (orchestrator handles git).
"@

    $exitCode = Invoke-OpenCode -Prompt $prompt
    if ($exitCode -ne 0) {
        Write-Log "ERROR: opencode exited with code $exitCode on Phase $($phase.Id). Stopping safely."
        exit 1
    }

    # Verify quality gates with bounded auto-fix retries
    $includeLive = ($RunLiveIntegrationTests.IsPresent -and $phase.Id -eq 7)
    $gateErrors = @(Invoke-QualityGates -IncludeLive $includeLive)
    $attempt = 0

    while ($gateErrors.Count -gt 0 -and $attempt -lt $MaxFixRetries) {
        $attempt++
        Write-Log "Gate failed on Phase $($phase.Id). Auto-fix attempt $attempt/$MaxFixRetries..."

        # Keep error snippet compact to save tokens
        $compactError = ($gateErrors -join "`n---`n")
        if ($compactError.Length -gt 6000) {
            $compactError = $compactError.Substring(0, 6000) + "`n...[truncated]"
        }

        $fixPrompt = @"
[MODE: AUTONOMOUS]
Quality gate failed after Phase $($phase.Id). Fix the issues below without disabling analyzers (<NoWarn>/#pragma) and without touching git:

$compactError

Run dotnet format, dotnet build TfsSync.slnx -c Release, and dotnet test --solution TfsSync.slnx -c Release --filter "Category!=Integration" to confirm green.
"@
        Invoke-OpenCode -Prompt $fixPrompt | Out-Null
        $gateErrors = @(Invoke-QualityGates -IncludeLive $includeLive)
    }

    if ($gateErrors.Count -gt 0) {
        Write-Log "FATAL: Phase $($phase.Id) still failing gates after $MaxFixRetries retries. Leaving working tree for manual inspection."
        Add-Content -Path $logFile -Value ($gateErrors -join "`n") -Encoding UTF8
        exit 1
    }

    # Commit & optional push
    $status = git status --porcelain
    if ($status) {
        git add -A
        # Safety check: ensure no .env file was ever staged
        $stagedEnv = git diff --cached --name-only | Where-Object { $_ -match '(^|/)\.env($|\.)' -and $_ -notmatch '\.env\.example$' }
        if ($stagedEnv) {
            git reset HEAD -- $stagedEnv | Out-Null
            Write-Log "WARNING: Unstaged sensitive file(s): $stagedEnv"
        }

        git commit -m $phase.Title | Out-Null
        Write-Log "Committed: $($phase.Title)"

        if ($Push) {
            git push -u origin $Branch | Out-Null
            Write-Log "Pushed '$Branch' to origin."
        }
    } else {
        Write-Log "No file changes detected for Phase $($phase.Id)."
    }

    Write-Log "PHASE $($phase.Id) COMPLETED SUCCESSFULLY."
}

Write-Log "ALL REQUESTED PHASES ($StartPhase..$EndPhase) COMPLETED GREEN!"
