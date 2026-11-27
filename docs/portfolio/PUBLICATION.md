# Publish a clean portfolio snapshot

Keep the development repository private. Its Git history contains personal author and committer addresses and an earlier country seed. Create the public history from the corrected tracked files. Keep the CLDR notice with the SQL migration. [Country data and license](../database/COUNTRY_DATA.md) · [GitHub commit email guidance](https://docs.github.com/en/account-and-profile/how-tos/email-preferences/setting-your-commit-email-address)

## Export the reviewed private commit

Complete the final review and commit the remediation in the private development repository first. Run this from its root in PowerShell. The destination must be a new directory under your Windows profile.

```powershell
$ErrorActionPreference = 'Stop'
if ($env:GIT_DIR -or $env:GIT_WORK_TREE -or $env:GIT_COMMON_DIR -or $env:GIT_INDEX_FILE) {
    throw 'Use a PowerShell session without Git directory or index overrides.'
}
$source = (Resolve-Path -LiteralPath '.').Path
$public = Join-Path $env:USERPROFILE 'DVLD-Public'
if (Test-Path -LiteralPath $public) { throw 'Choose a new destination directory.' }

$status = & git -C $source status --porcelain --untracked-files=all
if ($LASTEXITCODE -ne 0 -or $status) { throw 'Commit the reviewed files in the private repository first.' }
$seed = & git -C $source show 'HEAD:Database/10_iso_countries.sql'
if ($LASTEXITCODE -ne 0 -or -not ($seed -match '96e54b273d2da4ec6fbad350ba19ff23fa24a588')) {
    throw 'The private HEAD is missing the reviewed CLDR migration.'
}
& git -C $source cat-file -e 'HEAD:Database/ThirdParty/unicode-cldr-49-LICENSE.txt'
if ($LASTEXITCODE -ne 0) { throw 'The private HEAD is missing the required data license.' }

$archive = Join-Path ([IO.Path]::GetTempPath()) ('DVLD-public-' + [guid]::NewGuid().ToString('N') + '.zip')
& git -C $source archive --format=zip "--output=$archive" 'HEAD^{tree}'
if ($LASTEXITCODE -ne 0) { throw 'Could not export the reviewed tree.' }
Expand-Archive -LiteralPath $archive -DestinationPath $public
if (Test-Path -LiteralPath (Join-Path $public '.git')) { throw 'The snapshot must contain files only.' }
```

## Create the public repository’s first local commit

Open **GitHub → Settings → Emails** and copy the account’s GitHub-provided noreply address. Enable GitHub’s protection against pushes that expose your private email. In the same PowerShell session, run the following. The author and committer environment variables apply to this commit and are restored afterward.

```powershell
$name = (Read-Host 'Name to display publicly on the commit').Trim()
$noreply = (Read-Host 'GitHub-provided noreply email').Trim()
if (-not $name -or $noreply -notmatch '^[a-zA-Z0-9_.+-]+@users\.noreply\.github\.com$') {
    throw 'Enter a public display name and your GitHub-provided noreply address.'
}
if (Test-Path -LiteralPath (Join-Path $public '.git')) { throw 'Start with a fresh snapshot.' }
& git -C $public init -b main
if ($LASTEXITCODE -ne 0) { throw 'Could not initialize the snapshot.' }
& git -C $public add --all
if ($LASTEXITCODE -ne 0) { throw 'Could not stage the snapshot.' }
$sourcePaths = @(& git -C $source ls-tree -r --name-only HEAD)
if ($LASTEXITCODE -ne 0) { throw 'Could not list source paths.' }
$stagedPaths = @(& git -C $public diff --cached --name-only)
if ($LASTEXITCODE -ne 0 -or ($stagedPaths.Count -eq 0) -or (Compare-Object $sourcePaths $stagedPaths)) {
    throw 'Staged paths differ from the reviewed source tree.'
}
& git -C $public diff --cached --check
if ($LASTEXITCODE -ne 0) { throw 'Check the staged changes.' }

$identity = @{
    GIT_AUTHOR_NAME = $name
    GIT_AUTHOR_EMAIL = $noreply
    GIT_COMMITTER_NAME = $name
    GIT_COMMITTER_EMAIL = $noreply
}
$saved = @{}
foreach ($entry in $identity.Keys) { $saved[$entry] = [Environment]::GetEnvironmentVariable($entry, 'Process') }
try {
    foreach ($entry in $identity.Keys) { [Environment]::SetEnvironmentVariable($entry, $identity[$entry], 'Process') }
    & git -C $public commit -m 'Publish DVLD portfolio'
    if ($LASTEXITCODE -ne 0) { throw 'Could not commit the snapshot.' }
} finally {
    foreach ($entry in $saved.Keys) { [Environment]::SetEnvironmentVariable($entry, $saved[$entry], 'Process') }
}

$identities = @(& git -C $public log -1 '--format=%ae%n%ce')
if ($LASTEXITCODE -ne 0 -or $identities.Count -ne 2 -or @($identities | Where-Object { $_ -cne $noreply }).Count -ne 0) {
    throw 'The public commit must use the selected noreply address for both identities.'
}
$count = & git -C $public rev-list --all --count
if ($LASTEXITCODE -ne 0 -or $count -ne '1') { throw 'The snapshot must contain exactly one commit.' }
$refs = @(& git -C $public for-each-ref '--format=%(refname)')
if ($LASTEXITCODE -ne 0 -or $refs.Count -ne 1 -or $refs[0] -cne 'refs/heads/main') {
    throw 'The snapshot must contain only its main branch.'
}
& git -C $public status --short --branch
```

## Review before changing visibility

Inspect the snapshot’s file list, screenshots, notices, and commit metadata. Run the tests against an isolated database from the snapshot. If the review passes, create an empty **private** repository on GitHub with no starter files. Substitute its real HTTPS URL below and publish only the reviewed `main` branch from the snapshot directory.

```powershell
$origin = 'https://github.com/YOUR-ACCOUNT/YOUR-EMPTY-REPOSITORY.git'
if ($origin -match 'YOUR-') { throw 'Replace the example URL with the new private repository URL.' }
& git -C $public remote add origin $origin
if ($LASTEXITCODE -ne 0) { throw 'Could not set the snapshot remote.' }
& git -C $public push -u origin main
if ($LASTEXITCODE -ne 0) { throw 'Could not push the reviewed snapshot.' }
```

Review the private GitHub repository, including the single commit and the rendered README. Change its visibility to public only after that check. The development repository stays private. [GitHub repository visibility](https://docs.github.com/en/repositories/managing-your-repositorys-settings-and-features/managing-repository-settings/setting-repository-visibility)
