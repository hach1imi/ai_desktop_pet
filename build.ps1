[CmdletBinding()]
param([switch]$BuildOnly, [switch]$Offline)

$ErrorActionPreference = 'Stop'
$appName = if ($Offline) { 'HakimiPetOffline' } else { 'HakimiPet' }
$exeName = $appName + '.exe'
$exe = Join-Path $PSScriptRoot $exeName
$onlineExe = Join-Path $PSScriptRoot 'HakimiPet.exe'
$offlineExe = Join-Path $PSScriptRoot 'HakimiPetOffline.exe'
$framework = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
$session = (Get-Process -Id $PID).SessionId

function Get-ProjectPets([switch]$TargetOnly) {
    $names = if ($TargetOnly) { @($appName) } else { @('HakimiPet', 'HakimiPetOffline') }
    $paths = if ($TargetOnly) { @($exe) } else { @($onlineExe, $offlineExe) }
    $found = @()
    foreach ($n in $names) {
        $procs = Get-Process -Name $n -ErrorAction SilentlyContinue |
            Where-Object { $_.SessionId -eq $session -and ($paths -contains $_.Path) }
        if ($procs) { $found += $procs }
    }
    return $found
}

function Close-ProjectPet([System.Diagnostics.Process]$Pet) {
    # ShowInTaskbar=false leaves MainWindowHandle at zero. Close the WPF window itself.
    if (!('PetBuildWindow' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class PetBuildWindow {
    private delegate bool Visitor(IntPtr h, IntPtr param);
    [DllImport("user32.dll")] private static extern bool EnumWindows(Visitor visit, IntPtr param);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern int GetClassName(IntPtr h, StringBuilder text, int size);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr h, uint msg, IntPtr wp, IntPtr lp);
    public static void RequestClose(int id, string exeFile) {
        string prefix = "HwndWrapper[" + exeFile + ";";
        EnumWindows(delegate(IntPtr h, IntPtr param) {
            int pid;
            GetWindowThreadProcessId(h, out pid);
            if (pid == id) {
                var name = new StringBuilder(256);
                GetClassName(h, name, name.Capacity);
                if (name.ToString().StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE
            }
            return true;
        }, IntPtr.Zero);
    }
}
'@
    }
    $petExeFile = [IO.Path]::GetFileName($Pet.Path)
    if (!$Pet.HasExited) { [PetBuildWindow]::RequestClose($Pet.Id, $petExeFile) }
    if (!$Pet.WaitForExit(4000)) {
        if ($Pet.Path -ne $onlineExe -and $Pet.Path -ne $offlineExe) { throw 'Process identity changed.' }
        Write-Warning "Window did not close ($petExeFile). Stopping this instance only."
        Stop-Process -InputObject $Pet -Force
        if (!$Pet.WaitForExit(3000)) { throw "Timed out waiting for $petExeFile to stop." }
    }
}

function Start-ProjectPet([string]$TargetPath = $exe) {
    $pet = Start-Process -FilePath $TargetPath -WorkingDirectory $PSScriptRoot -WindowStyle Normal -PassThru
    if ($pet.WaitForExit(1500)) {
        throw "$([IO.Path]::GetFileName($TargetPath)) exited during startup (code $($pet.ExitCode)). Check for another copy running in this session."
    }
    Write-Host "[OK] Running $TargetPath (PID $($pet.Id))."
}

# Serialize builds across both online and offline editions so they never collide.
$lock = [Threading.Mutex]::new($false, 'Local\HakimiPetBuild')
$locked = $false
$restartPaths = @()
$installed = $false
$stage = $null
try {
    try { $locked = $lock.WaitOne(0) } catch [Threading.AbandonedMutexException] { $locked = $true }
    if (!$locked) { throw 'Another HakimiPet build is already running.' }
    if (!(Test-Path -LiteralPath $csc -PathType Leaf)) { throw "Compiler not found: $csc" }

    # Compile on the same volume, with the original assembly name. Never compile over a working EXE.
    $stage = New-Item -ItemType Directory -Path (Join-Path $PSScriptRoot ('.build-' + [guid]::NewGuid().ToString('N')))
    $new = Join-Path $stage.FullName $exeName
    $previous = Join-Path $stage.FullName 'previous.exe'

    # Only close the target edition being rebuilt so online and offline copies do not unexpectedly kill each other.
    $runningPets = @(Get-ProjectPets -TargetOnly)
    foreach ($pet in $runningPets) {
        if ($BuildOnly) { throw "Target $([IO.Path]::GetFileName($pet.Path)) is running. Exit it first or run without -BuildOnly." }
        Write-Host "Closing $($pet.Path) (PID $($pet.Id))..."
        if ($restartPaths -notcontains $pet.Path) { $restartPaths += $pet.Path }
        Close-ProjectPet $pet
    }

    if ($Offline) { Write-Host 'Compiling HakimiPetOffline (C# 5, OFFLINE_MODE)...' } else { Write-Host 'Compiling HakimiPet (C# 5)...' }
    $sources = 'HakimiPet.cs','Companions.cs','CodexFeed.cs','QwenCompanion.cs','Motion.cs','DuoInteractions.cs','SoloActions.cs','SplitMode.cs','Transitions.cs','PetConfig.cs','AstraNight.cs','NightSky.cs','AstraLeap.cs','PearlDragon.cs','StarDragonArt.cs','HakimiNight.cs','HakimiSky.cs','HakimiLeap.cs','NeonBoard.cs'
    $options = @(
        '/nologo', '/langversion:5', '/codepage:65001', '/target:winexe', '/optimize+',
        "/out:$new", "/win32icon:$PSScriptRoot\sprites\logo.ico",
        "/r:$framework\WPF\PresentationFramework.dll", "/r:$framework\WPF\PresentationCore.dll",
        "/r:$framework\WPF\UIAutomationClient.dll", "/r:$framework\WPF\UIAutomationTypes.dll",
        "/r:$framework\WPF\WindowsBase.dll", '/r:System.Xaml.dll', '/r:System.dll',
        '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', '/r:System.Web.Extensions.dll'
    )
    if ($Offline) { $options += '/define:OFFLINE_MODE' }
    foreach ($file in $sources) { $options += Join-Path $PSScriptRoot $file }
    & $csc @options
    if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $new -PathType Leaf)) {
        throw 'Compilation failed. Existing EXE was not changed.'
    }
    if (Test-Path -LiteralPath $exe -PathType Leaf) {
        [IO.File]::Replace($new, $exe, $previous)
    } else {
        [IO.File]::Move($new, $exe)
    }
    $installed = $true
    Write-Host "[OK] Built $exe"
    if (!$BuildOnly) {
        Write-Host "Starting $appName..."
        Start-ProjectPet $exe
    }
    if (Test-Path -LiteralPath $previous) { Remove-Item -LiteralPath $previous -ErrorAction Continue }
} catch {
    Write-Host "[ERROR] $($_.Exception.Message)" -ForegroundColor Red
    try {
        if ($installed -and (Test-Path -LiteralPath $previous)) {
            [IO.File]::Copy($previous, $exe, $true)
            Remove-Item -LiteralPath $previous
            Write-Host 'Restored the previous EXE.'
        }
        foreach ($rp in $restartPaths) {
            if (!(Get-ProjectPets -TargetOnly)) {
                Write-Host "Restarting previous instance ($rp)..."
                Start-ProjectPet $rp
            }
        }
    } catch {
        Write-Warning "Recovery failed: $($_.Exception.Message)"
    }
    exit 1
} finally {
    if ($stage) {
        if (Test-Path -LiteralPath $new) { Remove-Item -LiteralPath $new -ErrorAction Continue }
        # Delete only an empty staging folder. Keep the previous EXE if recovery failed.
        try { [IO.Directory]::Delete($stage.FullName) } catch { Write-Warning "Check $($stage.FullName)" }
    }
    if ($locked) { $lock.ReleaseMutex() }
    $lock.Dispose()
}
