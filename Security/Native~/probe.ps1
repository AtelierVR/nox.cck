param(
    [string]$Library = (Join-Path $PSScriptRoot 'build\nox_passkey.dll'),
    [string]$RpId = 'nox-probe',
    [switch]$Ceremony,
    [switch]$Assert
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path $Library)) {
    throw "The plugin was not found: $Library (run build.ps1 first)"
}

$source = @"
using System;
using System.Runtime.InteropServices;

public static class PasskeyProbe
{
    [DllImport(@"__LIBRARY__", CharSet = CharSet.Unicode)]
    private static extern int nox_passkey_version();

    [DllImport(@"__LIBRARY__", CharSet = CharSet.Unicode)]
    private static extern int nox_passkey_available();

    [DllImport("webauthn.dll")]
    private static extern uint WebAuthNGetApiVersionNumber();

    [DllImport("webauthn.dll")]
    private static extern int WebAuthNIsUserVerifyingPlatformAuthenticatorAvailable(out int available);

    [DllImport(@"__LIBRARY__", CharSet = CharSet.Unicode)]
    private static extern IntPtr nox_passkey_register(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string options, IntPtr window,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string pin);

    [DllImport(@"__LIBRARY__", CharSet = CharSet.Unicode)]
    private static extern IntPtr nox_passkey_authenticate(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string options, IntPtr window,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string pin);

    [DllImport(@"__LIBRARY__", CharSet = CharSet.Unicode)]
    private static extern IntPtr nox_passkey_last_error();

    [DllImport("kernel32")]
    private static extern IntPtr GetConsoleWindow();

    [DllImport(@"__LIBRARY__", CharSet = CharSet.Unicode)]
    private static extern void nox_passkey_free(IntPtr value);

    public static string Read(IntPtr pointer)
    {
        if (pointer == IntPtr.Zero) return null;

        var length = 0;
        while (Marshal.ReadByte(pointer, length) != 0) length++;

        var bytes = new byte[length];
        Marshal.Copy(pointer, bytes, 0, length);

        return System.Text.Encoding.UTF8.GetString(bytes);
    }

    public static string Ceremony(string options, bool assert)
    {
        var answer = assert
            ? nox_passkey_authenticate(options, IntPtr.Zero, null)
            : nox_passkey_register(options, IntPtr.Zero, null);
        if (answer == IntPtr.Zero)
        {
            var error = nox_passkey_last_error();
            var message = error == IntPtr.Zero ? "(no message)" : Read(error);
            if (error != IntPtr.Zero) nox_passkey_free(error);
            return "FAILED: " + message;
        }

        try { return "OK: " + Read(answer); }
        finally { nox_passkey_free(answer); }
    }

    public static string Run()
    {
        var lines = new System.Collections.Generic.List<string>();

        lines.Add("nox_passkey.dll   version = " + nox_passkey_version());
        lines.Add("nox_passkey.dll   available = " + nox_passkey_available());

        uint api;
        try { api = WebAuthNGetApiVersionNumber(); }
        catch (Exception error) { api = 0; lines.Add("webauthn.dll      unusable: " + error.Message); }

        lines.Add("webauthn.dll      api version = " + api);

        int platform;
        try { WebAuthNIsUserVerifyingPlatformAuthenticatorAvailable(out platform); }
        catch { platform = 0; }

        lines.Add("webauthn.dll      platform authenticator = " + (platform != 0));
        lines.Add("providers         plugin authenticators = " + (api >= 5 ? "supported" : "NOT supported by this Windows build"));

        return string.Join(Environment.NewLine, lines.ToArray());
    }
}
"@

$source = $source.Replace('__LIBRARY__', $Library)

Add-Type -TypeDefinition $source -Language CSharp

[PasskeyProbe]::Run()

if ($Ceremony -or $Assert) {
    function ConvertTo-Base64Url {
        param([byte[]]$Bytes)

        return [Convert]::ToBase64String($Bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_')
    }

    $options = [ordered]@{
        challenge        = ConvertTo-Base64Url ([byte[]]::new(32))
        rpId             = $RpId
        rp               = @{ id = $RpId; name = $RpId }
        user             = @{
            id          = ConvertTo-Base64Url ([Text.Encoding]::UTF8.GetBytes('probe'))
            name        = 'probe'
            displayName = 'Nox probe'
        }
        pubKeyCredParams = @(@{ type = 'public-key'; alg = -7 })
        allowCredentials = @()
        timeout          = 60000
        authenticatorSelection = @{ residentKey = 'required'; userVerification = 'preferred' }
        attestation      = 'none'
    }

    ''
    if ($Assert) {
        '--- assertion (Windows should offer the passkey stored for this site) ---'
    } else {
        '--- ceremony (the Windows dialog should list the available authenticators) ---'
    }

    $json = $options | ConvertTo-Json -Depth 5 -Compress
    [PasskeyProbe]::Ceremony($json, $Assert.IsPresent)
}

''

'--- Bitwarden processes ---'
$bitwarden = Get-Process -Name 'Bitwarden' -ErrorAction SilentlyContinue

if ($bitwarden) {
    $bitwarden | Select-Object Id, ProcessName, Path | Format-Table -AutoSize | Out-String
} else {
    'Bitwarden.exe is not running'
}

'--- Bitwarden install ---'
$paths = @(
    (Join-Path $env:LOCALAPPDATA 'Programs\Bitwarden\Bitwarden.exe'),
    (Join-Path ${env:ProgramFiles} 'Bitwarden\Bitwarden.exe')
)

foreach ($path in $paths) {
    if (Test-Path $path) { "found $path  ($((Get-Item $path).VersionInfo.FileVersion))" }
}

'--- passkey provider settings (HKCU) ---'
$keys = @(
    'HKCU:\Software\Microsoft\Windows\CurrentVersion\WebAuthn',
    'HKCU:\Software\Microsoft\Windows\CurrentVersion\Passkeys',
    'HKCU:\Software\Microsoft\Windows\CurrentVersion\WinBio',
    'HKCU:\Software\Bitwarden'
)

foreach ($key in $keys) {
    if (Test-Path $key) {
        "$key"
        Get-ChildItem $key -Recurse -ErrorAction SilentlyContinue |
            Select-Object -ExpandProperty Name |
            ForEach-Object { "  $_" }
    }
}




