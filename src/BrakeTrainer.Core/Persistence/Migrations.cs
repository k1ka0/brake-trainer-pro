namespace BrakeTrainer.Core.Persistence;

/// <summary>
/// Esquema do banco. Cada item é uma versão; a versão atual fica em PRAGMA user_version.
/// Nunca altere um script já publicado: crie um novo item no final.
/// </summary>
internal static class Migrations
{
    public static readonly string[] Scripts =
    [
        // v1: esquema inicial
        """
        CREATE TABLE usuarios (
            id INTEGER PRIMARY KEY,
            nome TEXT NOT NULL UNIQUE,
            criado_em TEXT NOT NULL
        );
        CREATE TABLE dispositivos (
            id INTEGER PRIMARY KEY,
            chave TEXT NOT NULL UNIQUE,
            nome TEXT NOT NULL,
            vid INTEGER,
            pid INTEGER
        );
        CREATE TABLE calibracoes (
            id INTEGER PRIMARY KEY,
            dispositivo_id INTEGER NOT NULL REFERENCES dispositivos(id),
            tipo TEXT NOT NULL,
            raw_min INTEGER NOT NULL,
            raw_max INTEGER NOT NULL,
            zona_baixa REAL NOT NULL,
            zona_alta REAL NOT NULL,
            invertido INTEGER NOT NULL,
            criado_em TEXT NOT NULL
        );
        CREATE TABLE exercicios (
            id_texto TEXT PRIMARY KEY,
            nome TEXT NOT NULL,
            categoria TEXT NOT NULL,
            dificuldade TEXT NOT NULL
        );
        CREATE TABLE sessoes (
            id INTEGER PRIMARY KEY,
            usuario_id INTEGER NOT NULL REFERENCES usuarios(id),
            dispositivo_id INTEGER REFERENCES dispositivos(id),
            calibracao_id INTEGER REFERENCES calibracoes(id),
            exercicio_id TEXT REFERENCES exercicios(id_texto),
            nome_treino TEXT NOT NULL,
            iniciado_em TEXT NOT NULL
        );
        CREATE TABLE tentativas (
            id INTEGER PRIMARY KEY,
            sessao_id INTEGER NOT NULL REFERENCES sessoes(id) ON DELETE CASCADE,
            numero INTEGER NOT NULL,
            nota REAL,
            erro_medio REAL,
            desvio REAL,
            resposta_s REAL,
            tempo_dentro_pct REAL,
            indicadores TEXT NOT NULL,
            dicas TEXT NOT NULL,
            criado_em TEXT NOT NULL
        );
        CREATE TABLE amostras (
            tentativa_id INTEGER NOT NULL REFERENCES tentativas(id) ON DELETE CASCADE,
            tempo_s REAL NOT NULL,
            pressao REAL NOT NULL,
            referencia REAL NOT NULL
        );
        CREATE INDEX ix_tentativas_sessao ON tentativas(sessao_id);
        CREATE INDEX ix_tentativas_criado ON tentativas(criado_em);
        CREATE INDEX ix_amostras_tentativa ON amostras(tentativa_id);
        """,
        // v2: modo da sessão (treino ou prova). Sessões antigas ficam como treino.
        "ALTER TABLE sessoes ADD COLUMN modo TEXT NOT NULL DEFAULT 'treino';",
        // v3: consistência de repetições (nota de 0 a 100, sessões com 2 ou mais tentativas)
        "ALTER TABLE sessoes ADD COLUMN consistencia REAL;",
    ];
}
