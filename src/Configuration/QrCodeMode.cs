namespace DataDock.Configuration;

/// <summary>
/// Handles the --show-qr startup mode: spins up a minimal HTTP server
/// that serves a TOTP QR code page for initial authenticator setup.
/// </summary>
internal static class QrCodeMode
{
    internal static async Task RunAsync(string[] args, AppSettings config)
    {
        if (config.Security.Mode == SecurityMode.NoAuth || string.IsNullOrWhiteSpace(config.Security.TotpSecret))
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.Error.WriteLine("[ERROR] --show-qr requires Auth or Mixed security mode with a TOTP secret configured.");
            Console.Error.WriteLine("        Set --security-mode Auth --totp-secret <BASE32_SECRET> and try again.");
            Console.ResetColor();
            return;
        }

        var qrBuilder = WebApplication.CreateSlimBuilder(args);
        qrBuilder.WebHost.ConfigureKestrel(k => k.ListenAnyIP(config.Network.HttpPort));

        var issuer = Uri.EscapeDataString("DataDock");
        var otpUri = $"otpauth://totp/{issuer}?secret={Uri.EscapeDataString(config.Security.TotpSecret)}"
                   + $"&issuer={issuer}"
                   + $"&algorithm=SHA1"
                   + $"&digits={config.Security.TotpDigits}"
                   + $"&period={config.Security.TotpPeriod}";

        var qrImageUrl = $"https://api.qrserver.com/v1/create-qr-code/?size=280x280&margin=2&data={Uri.EscapeDataString(otpUri)}";

        var qrHtml = $$"""
            <!DOCTYPE html>
            <html lang="en">
            <head>
              <meta charset="utf-8" />
              <meta name="viewport" content="width=device-width, initial-scale=1" />
              <title>DataDock &#8211; Scan QR Code</title>
              <style>
                * { box-sizing: border-box; margin: 0; padding: 0; }
                body { font-family: system-ui, sans-serif; background: #0f172a; color: #e2e8f0;
                       display: flex; justify-content: center; align-items: center; min-height: 100vh; }
                .card { background: #1e293b; border: 1px solid #334155; border-radius: 16px;
                        padding: 40px 48px; text-align: center; max-width: 440px; width: 100%; }
                h1 { font-size: 1.4rem; font-weight: 700; margin-bottom: 6px; color: #f1f5f9; }
                p.sub { font-size: 0.9rem; color: #94a3b8; margin-bottom: 28px; }
                .qr-wrap { background: #fff; border-radius: 12px; display: inline-block;
                            padding: 12px; margin-bottom: 24px; }
                .qr-wrap img { display: block; width: 280px; height: 280px; }
                .secret-label { font-size: 0.75rem; color: #64748b; margin-bottom: 6px; text-transform: uppercase; letter-spacing: .05em; }
                .secret { font-family: monospace; font-size: 1rem; background: #0f172a;
                           border: 1px solid #334155; border-radius: 8px; padding: 10px 16px;
                           color: #a5f3fc; word-break: break-all; margin-bottom: 20px; }
                .note { font-size: 0.8rem; color: #64748b; line-height: 1.5; }
                
              </style>
            </head>
            <body>
              <div class="card">
                <h1>&#128272; DataDock TOTP Setup</h1>
                <p class="sub">Scan with Google Authenticator (or any TOTP app)</p>
                <div class="qr-wrap">
                  <img src="{{qrImageUrl}}" alt="TOTP QR Code" />
                </div>
                <div class="secret-label">Manual entry secret</div>
                <div class="secret">{{config.Security.TotpSecret}}</div>
                <p class="note">Digits: {{config.Security.TotpDigits}} &nbsp;&middot;&nbsp; Period: {{config.Security.TotpPeriod}}s &nbsp;&middot;&nbsp; Algorithm: SHA1</p>
                <p class="note" style="margin-top:12px">After adding the account in your authenticator app,<br/>restart DataDock without <code>--show-qr</code> to launch normally.</p>
              </div>
            </body>
            </html>
            """;

        var qrApp = qrBuilder.Build();
        qrApp.MapFallback(() => Results.Content(qrHtml, "text/html"));

        Console.WriteLine("╔══════════════════════════════════════╗");
        Console.WriteLine("║       DataDock – QR Code mode        ║");
        Console.WriteLine("╚══════════════════════════════════════╝");
        Console.WriteLine($"  Open http://localhost:{config.Network.HttpPort} to scan your TOTP QR code.");
        Console.WriteLine($"  Security mode : {config.Security.Mode}");
        Console.WriteLine($"  TOTP secret   : {config.Security.TotpSecret}");
        Console.WriteLine();

        await qrApp.RunAsync();
    }
}
