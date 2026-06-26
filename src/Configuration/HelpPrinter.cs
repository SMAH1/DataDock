namespace DataDock.Configuration;

public static class HelpPrinter
{
    public static void Print()
    {
        Console.WriteLine("""
            DataDock – lightweight file & text sharing server
            ==================================================

            USAGE
              datadock [OPTIONS]

            OPTIONS
              --port <number>              HTTP port to listen on
                                           Env: DATADOCK_HTTP_PORT   Default: 6440

              --https-port <number>        HTTPS port to listen on
                                           Env: DATADOCK_HTTPS_PORT  Default: 6441

              --use-https <true|false>     Enable HTTPS (requires --pfx-path)
                                           Env: DATADOCK_USE_HTTPS   Default: false

              --pfx-path <path>            Path to PFX/PKCS#12 certificate file
                                           Env: DATADOCK_PFX_PATH    Default: (none)

              --pfx-password <password>    Password for the PFX file
                                           Env: DATADOCK_PFX_PASSWORD Default: (none)

              --security-mode <mode>       Security mode: NoAuth | Auth | Mixed
                                           Env: DATADOCK_SECURITY_MODE Default: NoAuth

              --no-auth                    Shorthand for --security-mode NoAuth

              --totp-secret <secret>       Base-32 TOTP shared secret (required for
                                           Auth and Mixed modes)
                                           Env: DATADOCK_TOTP_SECRET  Default: (none)

              --max-upload-size-mb <n>     Maximum upload size in MB (0 = unlimited)
                                           Env: DATADOCK_MAX_UPLOAD_SIZE_MB Default: 0

              --allowed-ips <list>         Comma-separated list of allowed client IPs or
                                           CIDR ranges. Empty = allow all.
                                           Env: DATADOCK_ALLOWED_IPS  Default: (allow all)
                                           Examples:
                                             "192.168.1.10"            single IP
                                             "192.168.1.0/24"          subnet
                                             "127.0.0.1,10.0.0.0/8"   multiple entries

              --show-qr                    Start a minimal server that shows only a TOTP
                                           QR-code page (for Google Authenticator setup).
                                           Requires Auth or Mixed mode with --totp-secret.
                                           Every URL returns the same QR-code page.

              --config-db                  Start a minimal server that serves a web panel
                                           for managing database-stored settings (key/value
                                           pairs loaded at startup with lower priority than
                                           env vars and CLI flags).  No authentication is
                                           required.  The config API endpoints are ONLY
                                           available in this mode.

              --help | -h                  Show this help and exit

            SECURITY MODES
              NoAuth   – No authentication. All users can upload, download, delete.
              Auth     – All operations require TOTP login.
                         Admin can mark items public for anonymous download.
              Mixed    – Anonymous users see and download public items only.
                         Authenticated admin has full access (upload, delete, etc.).

            CONFIGURATION PRECEDENCE (highest → lowest)
              1. CLI arguments
              2. Environment variables  (DATADOCK_* prefix)
              3. Database settings      (saved via the Web UI)
              4. appsettings.json
              5. Built-in defaults

            EXAMPLES
              # Simple HTTP server on default port 6440
              datadock

              # Custom port, no auth
              datadock --port 8080 --no-auth

              # HTTPS with PFX certificate
              datadock --use-https true --pfx-path ./cert.pfx --pfx-password s3cr3t

              # Auth TOTP auth
              datadock --security-mode Auth --totp-secret JBSWY3DPEHPK3PXP

              # Mixed mode with custom retention
              datadock --security-mode Mixed --totp-secret JBSWY3DPEHPK3PXP

            WEB UI
              Open http://localhost:<port> in your browser after starting the server.
            """);
    }
}
