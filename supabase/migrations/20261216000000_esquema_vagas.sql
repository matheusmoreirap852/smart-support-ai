-- Esquema de coleta de vagas de emprego (Supabase / Postgres)
-- Como usar: cole no SQL Editor do Supabase e rode, OU salve em
-- supabase/migrations/ e rode `supabase db push`.
-- Tudo com RLS ligado. O coletor grava com a service_role (ignora RLS);
-- o app (usuário logado) só lê vagas e mexe nas próprias candidaturas.

-- ---------- Tipos ----------
create type public.modalidade_trabalho as enum ('remoto', 'hibrido', 'presencial', 'nao_informado');
create type public.status_candidatura as enum ('salva', 'aplicada', 'entrevista', 'oferta', 'recusada', 'arquivada');

-- ---------- Empresas ----------
create table public.empresas (
  id          bigint generated always as identity primary key,
  nome        text not null,
  site        text,
  linkedin    text,
  criada_em   timestamptz not null default now(),
  constraint empresas_nome_unico unique (nome)
);

-- ---------- Vagas (preenchida pelo coletor) ----------
create table public.vagas (
  id             bigint generated always as identity primary key,
  fonte          text not null,                 -- ex.: 'linkedin', 'gupy', 'remotive', 'manual'
  id_externo     text not null,                 -- id da vaga na fonte (para não duplicar)
  url            text not null,
  titulo         text not null,
  empresa_id     bigint references public.empresas (id) on delete set null,
  local          text,
  modalidade     public.modalidade_trabalho not null default 'nao_informado',
  senioridade    text,                          -- 'junior', 'pleno', 'senior'...
  salario_min    numeric(12,2),
  salario_max    numeric(12,2),
  moeda          char(3) default 'BRL',
  descricao      text,
  tags           text[] not null default '{}',  -- ex.: {'.net','azure','angular'}
  publicada_em   timestamptz,
  coletada_em    timestamptz not null default now(),
  atualizada_em  timestamptz not null default now(),
  ativa          boolean not null default true,
  busca          tsvector generated always as (
                   setweight(to_tsvector('portuguese', coalesce(titulo, '')), 'A') ||
                   setweight(to_tsvector('portuguese', coalesce(descricao, '')), 'B')
                 ) stored,
  constraint vagas_fonte_id_unico unique (fonte, id_externo),
  constraint vagas_salario_ok check (salario_min is null or salario_max is null or salario_min <= salario_max)
);

create index vagas_publicada_em_idx on public.vagas (publicada_em desc);
create index vagas_empresa_idx      on public.vagas (empresa_id);
create index vagas_busca_idx        on public.vagas using gin (busca);
create index vagas_tags_idx         on public.vagas using gin (tags);

-- ---------- Candidaturas (por usuário) ----------
create table public.candidaturas (
  id            bigint generated always as identity primary key,
  user_id       uuid not null default auth.uid() references auth.users (id) on delete cascade,
  vaga_id       bigint not null references public.vagas (id) on delete cascade,
  status        public.status_candidatura not null default 'salva',
  notas         text,
  aplicada_em   timestamptz,
  criada_em     timestamptz not null default now(),
  atualizada_em timestamptz not null default now(),
  constraint candidaturas_unica unique (user_id, vaga_id)
);
create index candidaturas_vaga_idx on public.candidaturas (vaga_id);

-- ---------- Buscas salvas (filtros que o coletor usa) ----------
create table public.buscas_salvas (
  id          bigint generated always as identity primary key,
  user_id     uuid not null default auth.uid() references auth.users (id) on delete cascade,
  nome        text not null,
  termos      text not null,                   -- ex.: 'desenvolvedor .net azure'
  filtros     jsonb not null default '{}',     -- ex.: {"modalidade":"remoto","senioridade":"pleno"}
  ativa       boolean not null default true,
  criada_em   timestamptz not null default now()
);
create index buscas_salvas_user_idx on public.buscas_salvas (user_id);

-- ---------- atualizada_em automático ----------
create or replace function public.tocar_atualizada_em()
returns trigger
language plpgsql
set search_path = ''
as $$
begin
  new.atualizada_em := now();
  return new;
end;
$$;

create trigger vagas_atualizada_em        before update on public.vagas        for each row execute function public.tocar_atualizada_em();
create trigger candidaturas_atualizada_em before update on public.candidaturas for each row execute function public.tocar_atualizada_em();

-- ---------- Segurança (RLS) ----------
alter table public.empresas      enable row level security;
alter table public.vagas         enable row level security;
alter table public.candidaturas  enable row level security;
alter table public.buscas_salvas enable row level security;

-- Visitante sem login (chave anon) não vê nada.
revoke all on public.empresas, public.vagas, public.candidaturas, public.buscas_salvas from anon;

-- Empresas e vagas: qualquer usuário logado lê; só o coletor (service_role) grava.
create policy "logado le empresas" on public.empresas
  for select to authenticated using (true);
create policy "logado le vagas" on public.vagas
  for select to authenticated using (true);

-- Candidaturas e buscas: cada um só vê e altera as suas.
create policy "dono gerencia candidaturas" on public.candidaturas
  for all to authenticated
  using ((select auth.uid()) = user_id)
  with check ((select auth.uid()) = user_id);
create policy "dono gerencia buscas" on public.buscas_salvas
  for all to authenticated
  using ((select auth.uid()) = user_id)
  with check ((select auth.uid()) = user_id);
