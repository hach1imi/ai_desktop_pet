[CmdletBinding()]
param([switch]$BuildOnly)

$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot 'HakimiPet.exe'
$framework = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
$session = (Get-Process -Id $PID).SessionId

function Get-ProjectPet {
    Get-Process -Name HakimiPet -ErrorAction SilentlyContinue |
        Where-Object { $_.SessionId -eq $session -and $_.Path -eq $exe }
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
    public static void RequestClose(int id) {
        EnumWindows(delegate(IntPtr h, IntPtr param) {
            int pid;
            GetWindowThreadProcessId(h, out pid);
            if (pid == id) {
                var name = new StringBuilder(256);
                GetClassName(h, name, name.Capacity);
                if (name.ToString().StartsWith("HwndWrapper[HakimiPet.exe;", StringComparison.OrdinalIgnoreCase))
                    PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE
            }
            return true;
        }, IntPtr.Zero);
    }
}
'@
    }
    if (!$Pet.HasExited) { [PetBuildWindow]::RequestClose($Pet.Id) }
    if (!$Pet.WaitForExit(4000)) {
        if ($Pet.Path -ne $exe) { throw 'Process identity changed.' }
        Write-Warning 'Window did not close. Stopping this instance only.'
        Stop-Process -InputObject $Pet -Force
        if (!$Pet.WaitForExit(3000)) { throw 'Timed out waiting for HakimiPet to stop.' }
    }
}

function Start-ProjectPet {
    $pet = Start-Process -FilePath $exe -WorkingDirectory $PSScriptRoot -WindowStyle Normal -PassThru
    if ($pet.WaitForExit(1500)) {
        throw "HakimiPet exited during startup (code $($pet.ExitCode)). Check for another copy running in this session."
    }
    Write-Host "[OK] Running $exe (PID $($pet.Id))."
}

# The application itself is single-instance per logon session.
$lock = [Threading.Mutex]::new($false, 'Local\HakimiPetBuild')
$locked = $false
$restart = $false
$installed = $false
$stage = $null
try {
    try { $locked = $lock.WaitOne(0) } catch [Threading.AbandonedMutexException] { $locked = $true }
    if (!$locked) { throw 'Another HakimiPet build is already running.' }
    if (!(Test-Path -LiteralPath $csc -PathType Leaf)) { throw "Compiler not found: $csc" }

    # Compile on the same volume, with the original assembly name. Never compile over a working EXE.
    $stage = New-Item -ItemType Directory -Path (Join-Path $PSScriptRoot ('.build-' + [guid]::NewGuid().ToString('N')))
    $new = Join-Path $stage.FullName 'HakimiPet.exe'
    $previous = Join-Path $stage.FullName 'previous.exe'
    foreach ($pet in @(Get-ProjectPet)) {
        if ($BuildOnly) { throw 'This copy is running. Exit it first or run build.bat without -BuildOnly.' }
        Write-Host "Closing $exe (PID $($pet.Id))..."
        Close-ProjectPet $pet
        $restart = $true
    }

    Write-Host 'Compiling HakimiPet (C# 5)...'
    $sources = 'HakimiPet.cs','Companions.cs','CodexFeed.cs','QwenCompanion.cs','Motion.cs','DuoInteractions.cs','SoloActions.cs','Transitions.cs','PetConfig.cs','AstraNight.cs','NightSky.cs','AstraLeap.cs','PearlDragon.cs','StarDragonArt.cs','HakimiNight.cs','HakimiSky.cs','HakimiLeap.cs','NeonBoard.cs'
    $options = @(
        '/nologo', '/langversion:5', '/codepage:65001', '/target:winexe', '/optimize+',
        "/out:$new", "/win32icon:$PSScriptRoot\sprites\logo.ico",
        "/r:$framework\WPF\PresentationFramework.dll", "/r:$framework\WPF\PresentationCore.dll",
        "/r:$framework\WPF\UIAutomationClient.dll", "/r:$framework\WPF\UIAutomationTypes.dll",
        "/r:$framework\WPF\WindowsBase.dll", '/r:System.Xaml.dll', '/r:System.dll',
        '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', '/r:System.Web.Extensions.dll'
    )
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
        Write-Host 'Starting HakimiPet...'
        Start-ProjectPet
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
        if ($restart -and !(Get-ProjectPet)) {
            Write-Host 'Restarting the previous version...'
            Start-ProjectPet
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
