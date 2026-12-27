<#
.SYNOPSIS
Runs the Wolfgate test suites locally as fast as possible.

.DESCRIPTION
Builds once (or skips the build with -NoBuild), then runs Content.Tests and Content.IntegrationTests straight from
bin/ with --no-build, server GC and several NUnit workers (server/client pairs). The integration suite runs as two
test-host processes at once: EntityTest alone, and everything else. A filtered run (-Test, -Where or -Changed) is a single
process. Results land in test_results/<name>/; each run's summary line is printed.

.EXAMPLE
Tools/_WG/Testing/test.ps1                       # build, then the whole suite (CI's set: no ShipyardTest)
Tools/_WG/Testing/test.ps1 -Changed              # the tests of the modules this branch touches
Tools/_WG/Testing/test.ps1 -Changed -List        # only say what -Changed would run
Tools/_WG/Testing/test.ps1 -Test MyFixture       # one fixture or test, by name substring
Tools/_WG/Testing/test.ps1 -Where "test =~ 'Tests[.]_WG[.]Traders[.]'" -NoBuild
Tools/_WG/Testing/test.ps1 -Unit                  # Content.Tests only, no server start
Tools/_WG/Testing/test.ps1 -Workers 4 -Shipyard   # fewer pairs, include the vessel tests
#>
[CmdletBinding()]
param(
    # Substring of a test or fixture name; becomes "test =~ '<Test>'". Runs as one process.
    [string] $Test,
    # A raw NUnit where-expression (https://docs.nunit.org/articles/nunit/running-tests/Test-Selection-Language.html).
    [string] $Where,
    # The tests in the test folders of the Wolfgate modules changed against -Base, committed or not, and any changed
    # test file outside _WG. Code changed outside _WG is not mapped to tests. Runs as one process.
    [switch] $Changed,
    # What -Changed compares with.
    [string] $Base = 'origin/main',
    # Print what would run, then stop before the build.
    [switch] $List,
    # NUnit workers for the main integration process, i.e. server/client pairs kept alive at once. Each pair holds
    # 2 to 3 GB and about two cores; 8 saturated a 12700K, 12 was no faster. 0 sizes it from this machine.
    [int] $Workers = 0,
    # Run the integration suite as one process with -Workers workers instead of sharding it.
    [switch] $NoShards,
    # Skip dotnet build; run whatever is in bin/.
    [switch] $NoBuild,
    # Run only Content.Tests (pure logic, no server).
    [switch] $Unit,
    # Run only Content.IntegrationTests.
    [switch] $Integration,
    # Include the ShipyardTest fixtures (every vessel is bought and checked; CI leaves them out).
    [switch] $Shipyard,
    # Build configuration. DebugOpt is what CI runs.
    [string] $Configuration = 'DebugOpt'
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$results = Join-Path $root 'test_results'

# Processes of the integration suite. EntityTest is [NonParallelizable] and spawns every prototype, so it gets a
# one-worker process of its own instead of running alone at the end while the other workers idle.
$shards = [ordered]@{
    'entity' = "test =~ 'Tests[.]EntityTest[.]'"
    'main'   = "test !~ 'Tests[.]EntityTest[.]'"
}

# Several server/client pairs in one allocation-heavy process: workstation GC stalled every pair on each collection
# and made 8 pairs run no faster than 2. Server GC gives each core its own heap; the non-concurrent flavour is a
# few percent faster still for a batch job that nobody waits on interactively.
$env:DOTNET_gcServer = '1'
$env:DOTNET_GCConcurrent = '0'
# A heap per core in every test host held 18 GB and paged the machine when two runs overlapped; 6 heaps keep most of
# the speed. An explicit value in the environment wins.
if (-not $env:DOTNET_GCHeapCount) { $env:DOTNET_GCHeapCount = '6' }

# Below-normal priority, inherited by dotnet and its test hosts, so the desktop and other work stay responsive.
(Get-Process -Id $PID).PriorityClass = 'BelowNormal'

# Pairs this machine can hold: one per two logical cores and per 4 GB above the 16 GB that EntityTest's process, the
# build and the desktop need. 8 at most, as measured; 2 at least, as CI runs.
function Get-DefaultWorkers {
    $gb = [math]::Round([GC]::GetGCMemoryInfo().TotalAvailableMemoryBytes / 1GB)
    $byMemory = [math]::Floor(($gb - 16) / 4)
    $byCores = [math]::Floor([Environment]::ProcessorCount / 2)
    return [int] [math]::Max(2, [math]::Min(8, [math]::Min($byMemory, $byCores)))
}
if ($Workers -le 0) { $Workers = Get-DefaultWorkers }

# The where-clause for -Changed, and which suites have anything to run for it.
function Get-ChangedSelection {
    $mergeBase = git -C $root merge-base $Base HEAD
    if ($LASTEXITCODE -ne 0) { throw "no merge base with $Base; fetch it first" }
    $files = @(git -C $root diff --name-only $mergeBase 2>$null) + @(git -C $root ls-files --others --exclude-standard)
    $modules = @($files | ForEach-Object { if ($_ -match '(?:^|/)_WG/([^/]+)/') { $Matches[1] } } | Sort-Object -Unique)
    # A changed test file outside _WG is picked by the classes it declares, in their namespace. Its name says
    # neither: RestartRoundTest.cs declares RestartRoundNowTest, and WallConstruction.cs is a fixture too.
    $fixtures = @(); $changedUnit = $false; $changedIntegration = $false
    foreach ($file in $files) {
        if ($file -notmatch '^(Content\.IntegrationTests/Tests|Content\.Tests)/.*\.cs$' -or $file -match '/_WG/') { continue }
        $path = Join-Path $root $file
        if (-not (Test-Path $path)) { continue }   # deleted by the change
        $text = Get-Content $path -Raw
        if ($text -notmatch '(?m)^\s*namespace\s+([\w.]+)') { continue }
        $namespace = $Matches[1]
        foreach ($class in [regex]::Matches($text, '\bclass\s+(\w+)')) { $fixtures += "$namespace.$($class.Groups[1].Value)" }
        if ($file -match '^Content\.Tests/') { $changedUnit = $true } else { $changedIntegration = $true }
    }
    $fixtures = @($fixtures | Sort-Object -Unique)
    # A module's test folder is picked by what its files declare, not by its name: some folders hold partial classes
    # of a fixture that lives in another module's namespace.
    $own = @(); $strays = @(); $integration = @(); $unit = @()
    foreach ($module in $modules) {
        foreach ($suite in 'Content.IntegrationTests/Tests', 'Content.Tests') {
            $dir = Join-Path $root "$suite/_WG/$module"
            if (-not (Test-Path $dir)) { continue }
            $found = $false
            foreach ($file in Get-ChildItem $dir -Recurse -Filter *.cs -File) {
                $text = Get-Content $file.FullName -Raw
                if ($text -notmatch '(?m)^\s*namespace\s+([\w.]+)') { continue }
                $namespace = $Matches[1]
                $found = $true
                if ($namespace -match "[.]_WG[.]$module(?:[.]|$)") { $own += $module; continue }
                foreach ($class in [regex]::Matches($text, '\bclass\s+(\w+)')) { $strays += "$namespace.$($class.Groups[1].Value)" }
            }
            if ($found -and $suite -eq 'Content.Tests') { $unit += $module } elseif ($found) { $integration += $module }
        }
    }
    $own = @($own | Sort-Object -Unique)
    $strays = @($strays | Sort-Object -Unique)
    $untested = @($modules | Where-Object { $_ -notin $integration -and $_ -notin $unit -and
        (Test-Path (Join-Path $root "Content.Server/_WG/$_"), (Join-Path $root "Content.Shared/_WG/$_"), (Join-Path $root "Content.Client/_WG/$_")) -contains $true })
    # Game code outside _WG, and the test harness itself, belong to no test this can name.
    $other = @($files | Where-Object { $_ -match '\.(cs|xaml)$' -and $_ -notmatch '/_WG/' -and $_ -notmatch '^(Content\.IntegrationTests/Tests|Content\.Tests)/' })

    $parts = @()
    if ($own) { $parts += "test =~ '[.]_WG[.]($($own -join '|'))[.]'" }
    $declared = @($strays + $fixtures | Sort-Object -Unique)
    if ($declared) { $parts += "test =~ '^($(($declared | ForEach-Object { $_ -replace '[.]', '[.]' }) -join '|'))[.]'" }
    Write-Host ("changed against {0}: {1} files, modules: {2}" -f $Base, $files.Count, $(if ($modules) { $modules -join ', ' } else { 'none' }))
    if ($untested) { Write-Host "  no tests yet for: $($untested -join ', ')" }
    if ($other) { Write-Host "  $($other.Count) changed code files outside _WG or in the test harness are not mapped to tests; pick theirs with -Test" }
    return @{
        Other       = $other.Count
        Where       = $parts -join ' || '
        Unit        = [bool] ($unit -or $changedUnit)
        Integration = [bool] ($integration -or $changedIntegration)
    }
}

$selection = $null
if ($Changed) {
    $selection = Get-ChangedSelection
    if (-not $selection.Where) {
        Write-Host 'no tests belong to the changed files; nothing to run'
        exit 0
    }
    if (-not $selection.Unit) { $Integration = $true }
    if (-not $selection.Integration) { $Unit = $true }
}

# What each suite is filtered by. -Test is a literal substring: escape it for the regex. NUnit hands the escapes
# through untouched and has no escape for its own string delimiter, so a quote can't be matched this way.
$clauses = @()
if ($Test) {
    if ($Test.Contains("'")) { throw '-Test cannot contain a quote; use -Where with a "-delimited string' }
    $clauses += "test =~ '$([regex]::Escape($Test))'"
}
if ($Where) { $clauses += "($Where)" }
if ($selection) { $clauses += "($($selection.Where))" }
$unitWhere = $clauses -join ' && '
if (-not $Shipyard) { $clauses += "test !~ ShipyardTest" }
$integrationWhere = $clauses -join ' && '
$filtered = [bool] ($Test -or $Where -or $Changed)

if ($List) {
    Write-Host "workers: $Workers"
    if (-not $Integration) { Write-Host "unit: $(if ($unitWhere) { $unitWhere } else { 'every test' })" }
    if (-not $Unit) { Write-Host "integration: $(if ($integrationWhere) { $integrationWhere } else { 'every test' })$(if (-not ($NoShards -or $filtered)) { '  (EntityTest in a process of its own)' })" }
    exit 0
}

function Invoke-Build {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    # One build covers both suites: Content.IntegrationTests references Content.Tests.
    dotnet build (Join-Path $root 'Content.IntegrationTests/Content.IntegrationTests.csproj') -c $Configuration -m:6 -nr:false -v q -clp:ErrorsOnly
    if ($LASTEXITCODE -ne 0) { throw 'build failed' }
    Write-Host ("build: {0:n0} s" -f $sw.Elapsed.TotalSeconds)
}

function Get-TestArgs([string] $project, [string] $name, [string] $whereExpr, [int] $workerCount) {
    $dir = Join-Path $results $name
    New-Item -ItemType Directory -Force $dir | Out-Null
    Get-ChildItem $dir -File | Remove-Item -Force
    $list = @(
        'test', (Join-Path $root $project), '--no-build', '-c', $Configuration, '--nologo',
        '--logger', 'console;verbosity=minimal',
        '--',
        'NUnit.AssemblySelectLimit=100000',   # above 2000 selected tests the adapter silently runs the whole assembly
        'NUnit.ConsoleOut=0',
        "NUnit.WorkDirectory=$dir",
        'NUnit.TestOutputXml=.'
    )
    if ($whereExpr) { $list += "NUnit.Where=$whereExpr" }
    if ($workerCount -gt 0) {
        $list += "NUnit.NumberOfTestWorkers=$workerCount"
        $list += 'NUnit.MapWarningTo=Failed'   # as CI runs the integration suite: a warning fails the run
    }
    return $list
}

# The number of tests a run executed, from the NUnit XML it wrote (the console summary is localized). A run that
# selected nothing writes no XML.
function Get-TestCount([string] $dir) {
    $total = 0
    foreach ($file in Get-ChildItem $dir -Filter '*.xml' -File) {
        $total += [int] ([xml] (Get-Content $file.FullName -Raw)).'test-run'.total
    }
    return $total
}

function Format-Arg([string] $a) {
    if ($a -match '[\s"]') { '"' + ($a -replace '"', '\"') + '"' } else { $a }
}

# Runs a test command to completion, printing its summary line.
function Invoke-Suite([string] $name, [string[]] $testArgs) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $log = Join-Path $results "$name.log"
    & dotnet @testArgs | Tee-Object -FilePath $log | Where-Object { $_ -match '^\s*Failed\b|^(Passed|Failed)!' } | ForEach-Object { Write-Host "[$name] $_" }
    $ok = $LASTEXITCODE -eq 0
    $script:testsRun += Get-TestCount (Join-Path $results $name)
    Write-Host ("{0}: {1:n0} s" -f $name, $sw.Elapsed.TotalSeconds)
    return $ok
}

# Starts several test commands at once and waits for all of them.
function Invoke-Parallel([hashtable] $argsByName) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $procs = @{}
    foreach ($name in $argsByName.Keys) {
        $log = Join-Path $results "$name.log"
        $argLine = ($argsByName[$name] | ForEach-Object { Format-Arg $_ }) -join ' '
        $p = Start-Process dotnet -ArgumentList $argLine -NoNewWindow -PassThru -RedirectStandardOutput $log
        $null = $p.Handle   # without this, ExitCode reads null after the process ends
        $procs[$name] = $p
    }
    $ok = $true
    foreach ($name in $procs.Keys) {
        $p = $procs[$name]
        $p.WaitForExit()
        $log = Join-Path $results "$name.log"
        Get-Content $log | Where-Object { $_ -match '^\s*Failed\b' } | ForEach-Object { Write-Host "[$name] $_" }
        $summary = (Get-Content $log | Where-Object { $_ -match '^(Passed|Failed)!' }) -join ' '
        Write-Host ("[{0}] {1}" -f $name, $summary)
        if ($p.ExitCode -ne 0) { $ok = $false }
    }
    Write-Host ("integration: {0:n0} s wall" -f $sw.Elapsed.TotalSeconds)
    return $ok
}

# One run at a time across every checkout and worktree on this machine; a second run waits for the first.
$lock = [Threading.Mutex]::new($false, 'Global\WolfgateTestRun')
try {
    if (-not $lock.WaitOne(0)) {
        Write-Host 'another test run is in progress; waiting for it to finish'
        $null = $lock.WaitOne()
    }
}
catch [Threading.AbandonedMutexException] {
    # The previous holder died without releasing; the lock is ours now.
}

Push-Location $root
try {
    New-Item -ItemType Directory -Force $results | Out-Null
    if (-not $NoBuild) { Invoke-Build }

    $ok = $true
    $testsRun = 0
    if (-not $Integration) {
        $ok = (Invoke-Suite 'unit' (Get-TestArgs 'Content.Tests/Content.Tests.csproj' 'unit' $unitWhere 0)) -and $ok
    }
    if (-not $Unit) {
        $project = 'Content.IntegrationTests/Content.IntegrationTests.csproj'
        if ($NoShards -or $filtered) {
            $ok = (Invoke-Suite 'integration' (Get-TestArgs $project 'integration' $integrationWhere $Workers)) -and $ok
        }
        else {
            $byName = @{}
            foreach ($name in $shards.Keys) {
                $expr = $shards[$name]
                if ($integrationWhere) { $expr = "$expr && $integrationWhere" }
                $count = if ($name -eq 'entity') { 1 } else { $Workers }
                $byName[$name] = Get-TestArgs $project $name $expr $count
            }
            $ok = (Invoke-Parallel $byName) -and $ok
        }
    }

    if ($filtered -and $testsRun -eq 0) {
        # dotnet test exits 0 when a filter matches nothing; a typo in the name must not look like a pass.
        Write-Host 'no test matched the filter'
        $ok = $false
    }

    if ($selection -and $selection.Other) {
        # A pass here says nothing about the code -Changed could not map.
        Write-Host "partial: $($selection.Other) changed code files outside _WG or in the test harness had no tests picked for them"
    }
    if (-not $ok) { exit 1 }
}
finally {
    Pop-Location
    $lock.ReleaseMutex()
    $lock.Dispose()
}
