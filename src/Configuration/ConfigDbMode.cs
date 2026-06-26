using DataDock.Serialization;
using DataDock.Services;

namespace DataDock.Configuration;

/// <summary>
/// Handles the --config-db startup mode: opens the database and serves a
/// minimal web panel that lets the operator read and write the database-stored
/// settings (key/value pairs loaded by <see cref="ConfigurationLoader"/>).
///
/// No authentication is required – the panel is intentionally open so the
/// operator can configure the app before auth is set up.  The endpoints are
/// only registered when this mode is active; they are never present in the
/// normal application run.
/// </summary>
internal static class ConfigDbMode
{
    // ── Setting descriptors ───────────────────────────────────────────────────

    private sealed record SettingMeta(
        string Key,
        string Label,
        string Description,
        string Type,     // "int" | "bool" | "enum" | "string" | "password"
        string Default,
        string[] Options);

    private static readonly SettingMeta[] AllSettings =
    [
        new("HttpPort",        "HTTP Port",               "TCP port for the HTTP listener",                                       "int",      "6440", []),
        new("HttpsPort",       "HTTPS Port",              "TCP port for the HTTPS listener",                                      "int",      "6441", []),
        new("UseHttps",        "Use HTTPS",               "Enable HTTPS — requires a valid PFX certificate",                      "bool",     "false", ["true", "false"]),
        new("SecurityMode",    "Security Mode",           "NoAuth = open · Auth = TOTP required · Mixed = public items visible anonymously", "enum", "NoAuth", ["NoAuth", "Auth", "Mixed"]),
        new("TotpSecret",      "TOTP Secret",             "Base-32 TOTP shared secret (required for Auth / Mixed mode)",          "string",   "",      []),
        new("PfxPath",         "PFX Path",                "Path to PFX/PKCS#12 certificate file",                                 "string",   "",      []),
        new("PfxPassword",     "PFX Password",            "Password for the PFX certificate",                                     "password", "",      []),
        new("MaxUploadSizeMb", "Max Upload Size (MB)",    "Maximum upload size in MB — 0 means unlimited",                        "int",      "0",     []),
        new("UploadsPath",     "Uploads Directory",       "Filesystem path where uploaded files are stored",                      "string",   "./uploads", []),
        new("SessionMinutes",  "Session Duration (min)",  "How long an authenticated session stays valid",                        "int",      "720",   []),
        new("RetentionDays",   "Retention Days",          "Auto-delete items older than N days — 0 disables retention cleanup",   "int",      "0",     []),
        new("AllowedIps",      "Allowed IPs / CIDRs",     "Comma-separated allowed client IPs or CIDR ranges — empty = allow all","string",   "",      []),
    ];

    // ── Entry point ───────────────────────────────────────────────────────────

    internal static async Task RunAsync(string[] args, AppSettings config)
    {
        var db = new DatabaseService(config.Storage.DatabasePath);

        var webBuilder = WebApplication.CreateSlimBuilder(args);
        webBuilder.Services.ConfigureHttpJsonOptions(o =>
            o.SerializerOptions.TypeInfoResolverChain.Insert(0, AppJsonContext.Default));
        webBuilder.WebHost.ConfigureKestrel(k => k.ListenAnyIP(config.Network.HttpPort));

        var webApp = webBuilder.Build();

        // GET /api/config  ─ return all settings with their current DB values
        webApp.MapGet("/api/config", () =>
        {
            var stored = db.GetAllSettings();
            var entries = AllSettings.Select(m =>
            {
                stored.TryGetValue(m.Key, out var v);
                return new ConfigEntry(m.Key, v ?? string.Empty, m.Label, m.Description, m.Type, m.Default, m.Options);
            }).ToArray();
            return Results.Json(entries, AppJsonContext.Default.ConfigEntryArray);
        });

        // POST /api/config/{key}  ─ update or clear a single setting
        webApp.MapPost("/api/config/{key}", async (string key, HttpRequest request) =>
        {
            var meta = AllSettings.FirstOrDefault(m => m.Key == key);
            if (meta is null)
                return Results.Json(new ApiResult(false, "Unknown setting key."), AppJsonContext.Default.ApiResult);

            ConfigUpdateRequest? req;
            try
            {
                req = await request.ReadFromJsonAsync(AppJsonContext.Default.ConfigUpdateRequest);
            }
            catch
            {
                return Results.Json(new ApiResult(false, "Invalid JSON body."), AppJsonContext.Default.ApiResult);
            }

            if (req is null)
                return Results.Json(new ApiResult(false, "Empty request body."), AppJsonContext.Default.ApiResult);

            var value = req.Value?.Trim() ?? string.Empty;

            if (string.IsNullOrEmpty(value))
            {
                db.DeleteSetting(key);
                return Results.Json(new ApiResult(true, null), AppJsonContext.Default.ApiResult);
            }

            var (ok, err) = Validate(meta, value);
            if (!ok)
                return Results.Json(new ApiResult(false, err), AppJsonContext.Default.ApiResult);

            db.SetSetting(key, value);
            return Results.Json(new ApiResult(true, null), AppJsonContext.Default.ApiResult);
        });

        // Serve the management panel for every other request
        var panelHtml = BuildHtml();
        webApp.MapFallback(() => Results.Content(panelHtml, "text/html"));

        Console.WriteLine("╔══════════════════════════════════════╗");
        Console.WriteLine("║   DataDock – DB Config mode          ║");
        Console.WriteLine("╚══════════════════════════════════════╝");
        Console.WriteLine($"  Open http://localhost:{config.Network.HttpPort} to manage database settings.");
        Console.WriteLine($"  Database → {Path.GetFullPath(config.Storage.DatabasePath)}");
        Console.WriteLine($"  Settings stored here are overridden by environment variables and CLI flags.");
        Console.WriteLine();

        await webApp.RunAsync();
    }

    // ── Validation ────────────────────────────────────────────────────────────

    private static (bool ok, string? error) Validate(SettingMeta meta, string value)
    {
        // Clearing a setting (empty string) is always valid – loader falls back to default.
        if (string.IsNullOrEmpty(value)) return (true, null);

        return meta.Type switch
        {
            "int" => int.TryParse(value, out _)
                ? (true, null)
                : (false, $"'{meta.Label}' must be an integer."),

            "bool" => bool.TryParse(value, out _)
                ? (true, null)
                : (false, $"'{meta.Label}' must be 'true' or 'false'."),

            "enum" => meta.Options.Any(o => o.Equals(value, StringComparison.OrdinalIgnoreCase))
                ? (true, null)
                : (false, $"'{meta.Label}' must be one of: {string.Join(", ", meta.Options)}."),

            _ => (true, null)
        };
    }

    // ── HTML management panel ─────────────────────────────────────────────────

    private static string BuildHtml() => """
        <!DOCTYPE html>
        <html lang="en">
        <head>
          <meta charset="utf-8" />
          <meta name="viewport" content="width=device-width, initial-scale=1" />
          <title>DataDock – Database Settings</title>
          <style>
            *, *::before, *::after { box-sizing: border-box; margin: 0; padding: 0; }
            body { font-family: system-ui, sans-serif; background: #0f172a; color: #e2e8f0;
                   padding: 32px 16px; min-height: 100vh; }
            h1 { text-align: center; font-size: 1.45rem; font-weight: 700; color: #f1f5f9; margin-bottom: 4px; }
            .subtitle { text-align: center; font-size: 0.82rem; color: #64748b; margin-bottom: 28px; line-height: 1.6; }
            .card { background: #1e293b; border: 1px solid #334155; border-radius: 12px;
                    max-width: 820px; margin: 0 auto; overflow: hidden; }
            .header-row { background: #0f172a; padding: 10px 20px;
                          font-size: 0.72rem; text-transform: uppercase; letter-spacing: .07em; color: #475569;
                          display: grid; grid-template-columns: 210px 1fr 90px; gap: 12px; align-items: center; }
            .setting-row { display: grid; grid-template-columns: 210px 1fr 90px; align-items: start;
                           gap: 12px; padding: 14px 20px; border-top: 1px solid #273449; }
            .setting-row:nth-child(even) { background: #243044; }
            .label { font-weight: 600; font-size: 0.875rem; color: #cbd5e1; }
            .desc  { font-size: 0.72rem; color: #64748b; margin-top: 3px; line-height: 1.45; }
            .input-col input, .input-col select {
              width: 100%; background: #0f172a; border: 1px solid #334155; border-radius: 6px;
              padding: 7px 10px; color: #e2e8f0; font-size: 0.875rem; outline: none;
              transition: border-color .15s;
            }
            .input-col input:focus, .input-col select:focus { border-color: #38bdf8; }
            .status { font-size: 0.72rem; margin-top: 4px; min-height: 14px; }
            .status.ok  { color: #4ade80; }
            .status.err { color: #f87171; }
            .btn-col { display: flex; justify-content: flex-end; padding-top: 2px; }
            .btn-save { background: #0ea5e9; color: #fff; border: none; border-radius: 6px;
                        padding: 7px 16px; font-size: 0.82rem; cursor: pointer; white-space: nowrap;
                        transition: background .15s; }
            .btn-save:hover:not(:disabled) { background: #38bdf8; }
            .btn-save:disabled { background: #334155; cursor: default; }
            #loadError { text-align: center; color: #f87171; padding: 28px; }
            .badge { display: inline-block; font-size: 0.65rem; background: #1d4ed8; color: #bfdbfe;
                     border-radius: 4px; padding: 1px 5px; margin-left: 5px; vertical-align: middle; }
          </style>
        </head>
        <body>
          <h1>&#9881;&#65039; DataDock &ndash; Database Settings</h1>
          <p class="subtitle">
            These settings are stored in the database and loaded at startup.<br/>
            They are overridden by environment variables (<code>DATADOCK_*</code>) and CLI flags.<br/>
            Leave a field empty to clear it and fall back to the built-in default.
          </p>
          <div class="card">
            <div class="header-row"><span>Setting</span><span>Value</span><span></span></div>
            <div id="rows"><div id="loadError" style="display:none"></div></div>
          </div>

          <script>
            async function load() {
              let entries;
              try {
                const r = await fetch('/api/config');
                if (!r.ok) throw new Error('HTTP ' + r.status);
                entries = await r.json();
              } catch (e) {
                const el = document.getElementById('loadError');
                el.style.display = '';
                el.textContent = 'Failed to load settings: ' + e.message;
                return;
              }
              const container = document.getElementById('rows');
              entries.forEach(e => container.appendChild(buildRow(e)));
            }

            function buildRow(entry) {
              const row = document.createElement('div');
              row.className = 'setting-row';

              // Label cell
              const labelCell = document.createElement('div');
              const keyBadge = entry.type === 'password' ? '' :
                `<span class="badge">${entry.type}</span>`;
              labelCell.innerHTML =
                `<div class="label">${entry.label}${keyBadge}</div>` +
                `<div class="desc">${entry.description}</div>`;

              // Input cell
              const inputCol = document.createElement('div');
              inputCol.className = 'input-col';

              let input;
              if (entry.type === 'bool') {
                input = document.createElement('select');
                [['', `(default: ${entry.default || 'not set'})`], ['true', 'true'], ['false', 'false']]
                  .forEach(([val, label]) => {
                    const opt = document.createElement('option');
                    opt.value = val; opt.textContent = label;
                    if (val === entry.value) opt.selected = true;
                    input.appendChild(opt);
                  });
              } else if (entry.type === 'enum' && entry.options && entry.options.length > 0) {
                input = document.createElement('select');
                [['', `(default: ${entry.default || 'not set'})`], ...entry.options.map(o => [o, o])]
                  .forEach(([val, label]) => {
                    const opt = document.createElement('option');
                    opt.value = val; opt.textContent = label;
                    if (val === entry.value) opt.selected = true;
                    input.appendChild(opt);
                  });
              } else {
                input = document.createElement('input');
                input.type = entry.type === 'password' ? 'password' : 'text';
                input.value = entry.value;
                input.placeholder = entry.default ? `default: ${entry.default}` : '(not set — clear = use default)';
                if (entry.type === 'int') input.inputMode = 'numeric';
              }
              input.id = 'input_' + entry.key;

              const statusEl = document.createElement('div');
              statusEl.className = 'status';
              statusEl.id = 'status_' + entry.key;

              inputCol.appendChild(input);
              inputCol.appendChild(statusEl);

              // Button cell
              const btnCol = document.createElement('div');
              btnCol.className = 'btn-col';
              const btn = document.createElement('button');
              btn.className = 'btn-save';
              btn.textContent = 'Save';
              btn.onclick = () => save(entry.key, input, statusEl, btn);
              btnCol.appendChild(btn);

              row.appendChild(labelCell);
              row.appendChild(inputCol);
              row.appendChild(btnCol);
              return row;
            }

            async function save(key, input, statusEl, btn) {
              btn.disabled = true;
              statusEl.className = 'status';
              statusEl.textContent = '';
              try {
                const r = await fetch('/api/config/' + key, {
                  method: 'POST',
                  headers: { 'Content-Type': 'application/json' },
                  body: JSON.stringify({ value: input.value })
                });
                const data = await r.json();
                if (data.success) {
                  statusEl.className = 'status ok';
                  statusEl.textContent = 'Saved \u2713';
                } else {
                  statusEl.className = 'status err';
                  statusEl.textContent = data.message || 'Error';
                }
              } catch (e) {
                statusEl.className = 'status err';
                statusEl.textContent = 'Network error';
              }
              btn.disabled = false;
              setTimeout(() => { statusEl.textContent = ''; }, 3500);
            }

            load();
          </script>
        </body>
        </html>
        """;
}
