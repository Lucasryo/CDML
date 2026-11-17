using CDML.Dominio.Consultorio;
using CDML.Infraestrutura.Persistencia;
using CDML.Testes.Financeiro.Apoio;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace CDML.Testes.Consultorio.V8;

/// <summary>
/// Um teste do consultório v8 com PostgreSQL de verdade. As tabelas novas (ProcedimentosNosAtendimentos e
/// GlicemiasNosAtendimentos) entram com a migração da integração: enquanto o modelo das migrações não as tem, o teste aparece
/// como pulado (e diz por quê), nunca como verde nem como falha de banco sem tabela.
/// </summary>
public sealed class FatoComBancoV8Attribute : FactAttribute
{
    public FatoComBancoV8Attribute()
    {
        if (string.IsNullOrWhiteSpace(AmbienteComBanco.Conexao))
        {
            Skip = "Defina CDML_TESTES_POSTGRES para rodar os testes com PostgreSQL de verdade.";
        }
        else if (!MigracoesTemAsTabelasV8())
        {
            Skip = "As tabelas do consultório v8 entram com a migração da integração (ainda não gerada nesta branch).";
        }
    }

    private static bool MigracoesTemAsTabelasV8()
    {
        var snapshot = typeof(BancoCdml).Assembly.GetTypes().FirstOrDefault(t => typeof(ModelSnapshot).IsAssignableFrom(t) && !t.IsAbstract);
        if (snapshot is null || Activator.CreateInstance(snapshot) is not ModelSnapshot s)
        {
            return false;
        }

        return s.Model.FindEntityType(typeof(ProcedimentoNoAtendimento).FullName!) is not null
            && s.Model.FindEntityType(typeof(GlicemiaNoAtendimento).FullName!) is not null;
    }
}
