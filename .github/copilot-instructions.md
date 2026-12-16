# Instruções para o GitHub Copilot

## Banco Supabase (vagas de emprego)

- O esquema do Supabase fica em `supabase/migrations/`. Cada mudança no banco é um **arquivo novo** de migration, criado com `npx supabase migration new <nome>` (formato `AAAAMMDDHHMMSS_nome.sql`).
- Nunca edite uma migration que já foi para a `main`: ela já rodou no banco. Crie outra que corrija.
- Toda tabela nova em `public` precisa de `alter table ... enable row level security;` e de policies explícitas. Visitante sem login (`anon`) não deve ler nada por padrão.
- Dados por usuário usam `user_id uuid not null default auth.uid() references auth.users(id)` e policies com `(select auth.uid()) = user_id`.
- Funções em SQL usam `set search_path = ''` e nomes qualificados (`public.tabela`).
- O workflow `.github/workflows/supabase-migrations.yml` mostra as migrations pendentes no PR e aplica na `main`. Não rode `db push` à mão contra o projeto remoto.
- Nunca coloque chaves `service_role`/secret, senha do banco ou connection string no código, no Angular ou em `appsettings.json`. No .NET use User Secrets em dev e Key Vault/App Settings na Azure.
