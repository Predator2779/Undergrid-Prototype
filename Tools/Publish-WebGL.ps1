param(
    [Parameter(Mandatory = $true)]
    [string] $BuildPath
)

$ErrorActionPreference = 'Stop'
$repositoryPath = Split-Path -Parent $PSScriptRoot
$branch = 'gh-pages'
$branchRef = "refs/heads/$branch"

function Invoke-Git {
    & git @args
    if ($LASTEXITCODE -ne 0) {
        throw "Git $($args[2]) failed with exit code $LASTEXITCODE."
    }
}

$build = Get-Item -LiteralPath $BuildPath
if (!$build.PSIsContainer) { throw 'BuildPath must be the Unity Web build folder.' }
$entryPoint = Join-Path $build.FullName 'index.html'
if (!(Test-Path -LiteralPath $entryPoint -PathType Leaf)) { throw 'Unity Web build index.html is missing.' }

$html = Get-Content -LiteralPath $entryPoint -Raw
$assets = [regex]::Matches($html, "'(?<path>Build/[^']+)'")
if ($assets.Count -lt 4) { throw 'index.html must reference the Unity loader, data, framework and WebAssembly files.' }
foreach ($asset in $assets) {
    $relativePath = $asset.Groups['path'].Value
    if ($relativePath -notmatch '^Build/[^/\\]+$' -or
        !(Test-Path -LiteralPath (Join-Path $build.FullName $relativePath) -PathType Leaf)) {
        throw "Invalid or missing build file: $relativePath"
    }
}

$repo = @('-C', $repositoryPath)
$remote = Invoke-Git @repo remote get-url origin
$previous = Invoke-Git @repo ls-remote --heads origin $branchRef
$temporaryRoot = (Get-Item -LiteralPath (Join-Path $env:LOCALAPPDATA 'Temp')).FullName
$publishPath = Join-Path $temporaryRoot ('undergrid-pages-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $publishPath | Out-Null
try {
    $publish = @('-C', $publishPath)
    Invoke-Git @publish init --quiet --initial-branch=$branch
    Invoke-Git @publish remote add origin $remote
    if ($previous) {
        Invoke-Git @publish fetch --depth=1 origin $branchRef
        Invoke-Git @publish reset --quiet --mixed FETCH_HEAD
    }

    Copy-Item -LiteralPath $entryPoint -Destination $publishPath
    foreach ($directory in 'Build', 'StreamingAssets', 'TemplateData') {
        $source = Join-Path $build.FullName $directory
        if (Test-Path -LiteralPath $source -PathType Container) {
            Copy-Item -LiteralPath $source -Destination $publishPath -Recurse
        }
    }
    New-Item -ItemType File -Path (Join-Path $publishPath '.nojekyll') | Out-Null
    Set-Content -LiteralPath (Join-Path $publishPath '.gitattributes') -Value '* -text' -Encoding ASCII
    Invoke-Git @publish add --force --all

    & git @publish diff --cached --quiet
    if ($LASTEXITCODE -eq 0) {
        Write-Output 'This WebGL build is already on the publishing branch.'
        return
    }
    if ($LASTEXITCODE -ne 1) { throw 'Git could not compare the WebGL builds.' }

    $authorName = Invoke-Git @repo config user.name
    $authorEmail = Invoke-Git @repo config user.email
    Invoke-Git @publish -c "user.name=$authorName" -c "user.email=$authorEmail" commit -m 'Publish Undergrid WebGL'
    Invoke-Git @publish push origin "HEAD:$branchRef"
    Write-Output 'Build uploaded. GitHub Pages will deploy it automatically.'
}
finally {
    $resolved = (Resolve-Path -LiteralPath $publishPath).Path
    if ($resolved -eq $publishPath -and (Split-Path $resolved -Parent) -eq $temporaryRoot) {
        Remove-Item -LiteralPath $resolved -Recurse -Force -ErrorAction Continue
    }
}
