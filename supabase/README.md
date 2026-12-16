# Supabase

This directory holds the local configuration for your Supabase project, along with the migrations, functions, and seed data you add over time. Commit it to version control, but leave out local CLI state such as `.temp/` and any file with secrets, like `functions/.env`.

Run `supabase --help` to see what the CLI can do, or read the [local development guide](https://supabase.com/docs/guides/local-development).

[Supabase](https://supabase.com) is an open source Postgres development platform.

## Como este repositório usa o Supabase

- `migrations/`: esquema do banco de vagas. Nova mudança: `npx supabase migration new <nome>` e escreva o SQL no arquivo criado.
- Ao abrir um PR que mexe em `migrations/`, o GitHub Actions mostra o que seria aplicado (dry-run). Ao fazer merge na `main`, ele aplica no projeto Supabase.
- Configuração única: crie o secret `SUPABASE_DB_URL` no repositório (Settings > Secrets and variables > Actions) com a string do **Session pooler** do botão Connect, já com a senha.
