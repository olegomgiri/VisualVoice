param([switch]$Checks)
$ErrorActionPreference = 'Stop'

$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The 64-bit .NET Framework 4 compiler was not found.'
}

$sources = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' -File |
    Sort-Object Name | ForEach-Object { $_.FullName })
$options = @('/nologo', '/utf8output', '/codepage:65001', '/langversion:5', '/platform:x64', '/optimize+', '/warn:4',
    '/reference:System.Drawing.dll', '/reference:System.Windows.Forms.dll', '/reference:System.Xml.dll',
    '/reference:System.Runtime.Serialization.dll')
# Шейдеры видеокарты встраиваются в EXE, отдельные файлы рядом с программой не нужны.
foreach ($shader in Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'shaders') -Filter '*.glsl' -File) {
    $options += ('/resource:' + $shader.FullName + ',shaders.' + $shader.Name)
}

if ($Checks) {
    $sources += Join-Path $PSScriptRoot 'tests\Checks.cs'
    $options += '/target:exe', '/main:VoiceGeometry.Checks', ('/out:' + (Join-Path $PSScriptRoot 'VoiceGeometry.Checks.exe'))
} else {
    $options += '/target:winexe', '/main:VoiceGeometry.Program', ('/win32manifest:' + (Join-Path $PSScriptRoot 'app.manifest')),
        ('/out:' + (Join-Path $PSScriptRoot 'Voice Geometry.exe'))
}

& $compiler @options @sources
if ($LASTEXITCODE -ne 0) { throw "C# compilation failed ($LASTEXITCODE)." }
