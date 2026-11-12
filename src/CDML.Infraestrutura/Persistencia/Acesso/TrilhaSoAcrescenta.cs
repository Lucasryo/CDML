namespace CDML.Infraestrutura.Persistencia.Acesso;

/// <summary>
/// O SQL que torna a trilha de acesso só-acréscimo no PostgreSQL: alterar, apagar ou truncar
/// <c>acesso_trilha</c> é recusado pelo próprio banco, não só pelo código. Quem integra coloca
/// <see cref="Criar"/> no Up da migração que cria a tabela e <see cref="Remover"/> no Down
/// (<c>migrationBuilder.Sql(TrilhaSoAcrescenta.Criar)</c>). Os testes de banco real aplicam o mesmo texto.
/// </summary>
public static class TrilhaSoAcrescenta
{
    public const string Criar = """
        CREATE OR REPLACE FUNCTION cdml.acesso_trilha_so_acrescenta() RETURNS trigger
        LANGUAGE plpgsql AS $$
        BEGIN
            RAISE EXCEPTION 'A trilha de acesso só aceita acréscimo (%).', TG_OP USING ERRCODE = '42501';
        END;
        $$;
        DROP TRIGGER IF EXISTS acesso_trilha_sem_alteracao ON cdml.acesso_trilha;
        CREATE TRIGGER acesso_trilha_sem_alteracao BEFORE UPDATE OR DELETE ON cdml.acesso_trilha
            FOR EACH ROW EXECUTE FUNCTION cdml.acesso_trilha_so_acrescenta();
        DROP TRIGGER IF EXISTS acesso_trilha_sem_truncar ON cdml.acesso_trilha;
        CREATE TRIGGER acesso_trilha_sem_truncar BEFORE TRUNCATE ON cdml.acesso_trilha
            FOR EACH STATEMENT EXECUTE FUNCTION cdml.acesso_trilha_so_acrescenta();
        """;

    public const string Remover = """
        DROP TRIGGER IF EXISTS acesso_trilha_sem_truncar ON cdml.acesso_trilha;
        DROP TRIGGER IF EXISTS acesso_trilha_sem_alteracao ON cdml.acesso_trilha;
        DROP FUNCTION IF EXISTS cdml.acesso_trilha_so_acrescenta();
        """;
}
