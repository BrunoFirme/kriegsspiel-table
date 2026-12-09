function Find-GodotConsole {
    Get-ChildItem (Join-Path $env:LOCALAPPDATA "Microsoft\WinGet\Packages") -Directory -Filter "GodotEngine.GodotEngine.Mono*" -ErrorAction SilentlyContinue |
        ForEach-Object { Get-ChildItem $_.FullName -Recurse -Filter "Godot_v*_mono_win64_console.exe" } | Select-Object -First 1
}

$neverFocused = "[display]`n`nwindow/size/no_focus=true`n"

function Open-WindowsUnfocused($app) {
    $file = Join-Path $app "override.cfg"
    if ((Test-Path $file) -and [IO.File]::ReadAllText($file) -ne $neverFocused) { return $null }
    [IO.File]::WriteAllText($file, $neverFocused)
    $file
}

function Close-WindowsUnfocused($app) {
    $file = Join-Path $app "override.cfg"
    if ((Test-Path $file) -and [IO.File]::ReadAllText($file) -eq $neverFocused) { Remove-Item -Force $file }
}

function With-UserFoldersIn($run, [scriptblock]$body) {
    $names = "APPDATA", "LOCALAPPDATA", "TEMP", "TMP", "KTABLE_USER_DIR"
    $kept = @{}; foreach ($n in $names) { $kept[$n] = [Environment]::GetEnvironmentVariable($n) }
    try {
        foreach ($n in $names) { New-Item -ItemType Directory -Force (Join-Path $run $n) | Out-Null; [Environment]::SetEnvironmentVariable($n, (Join-Path $run $n)) }
        & $body
    }
    finally {
        foreach ($n in $names) { [Environment]::SetEnvironmentVariable($n, $kept[$n]) }
    }
}
