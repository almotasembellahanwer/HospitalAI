# Path table: Unsloth provider and default model

| Path | Expected | Covered by |
|---|---|---|
| Providers list, server up | `unsloth` available with the served model | `test_unsloth.py` |
| Server down, slow, still loading, wrong key, bad JSON or wrong shape | `available: false`, no 500 | `test_unsloth.py` |
| SOAP draft | prompt, schema, temperature 0 and thinking off are sent; draft returned | `test_unsloth.py`, live |
| Summary, Arabic | plain text, no schema sent | `test_unsloth.py`, live |
| Invalid, empty or null output | one retry, then 502 | `test_unsloth.py` |
| Model not served | 400 | `test_unsloth.py` |
| Failure or context overflow during generation | 503 | `test_unsloth.py` |
| URL, key and timeout configured | used; key sent as a bearer token | `test_unsloth.py`, `test_config.py` |
| New database | default is `unsloth` / `unsloth/Qwen3.5-4B-GGUF` | `CopilotApiTests` |
| Existing database, default untouched | moves to the new default, and back on rollback | `DefaultModelMigrationTests` |
| Existing database, model chosen by an admin | kept | `DefaultModelMigrationTests` |
| Switch to Ollama at runtime | next call uses it | `CopilotApiTests` |
| Live call through Ollama | | not covered: Ollama isn't installed on the dev PC |
| Serving through `unsloth studio run` | | not covered: only `llama-server` was tried |