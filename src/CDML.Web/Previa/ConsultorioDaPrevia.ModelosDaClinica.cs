using System.Collections.Concurrent;
using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Web.Contratos;

namespace CDML.Web.Previa;

/// <summary>
/// v105 (dono, 02/12/2026): os modelos de documento DA CLÍNICA na prévia, em memória, com as regras do domínio (ModeloDaClinica).
/// A gestão (ModelosDaClinica: Master e Gerente) cria, edita e arquiva; o profissional usa, depois dos dele. Um semeado, fictício.
/// </summary>
public sealed partial class ConsultorioDaPrevia
{
    internal readonly ConcurrentDictionary<Guid, ModeloDaClinica> DaClinica = new();
    private int _semeadoDaClinica;

    private void SemearDaClinica(DateTimeOffset agora)
    {
        if (Interlocked.Exchange(ref _semeadoDaClinica, 1) == 1) return;
        var m = ModeloDaClinica.Criar(TipoDeModeloDeTexto.Atestado, "Repouso após procedimento",
            "Repouso relativo, sem esforço físico, pelo período indicado.", "Gestão da prévia", agora);
        DaClinica[m.Id] = m;
    }

    private sealed partial class Docs
    {
        private bool CuidaDaClinica => usuario.Pode(PermissoesDoConsultorio.ModelosDaClinica);

        private bool LeOsDaClinica => CuidaDaClinica || usuario.Pode(PermissoesDoConsultorio.EmitirEmNome);

        private List<ModeloDeTextoNaTela> TextosDaClinica()
        {
            banco.SemearDaClinica(relogio.Agora);
            return banco.DaClinica.Values.Where(m => m.Ativo).OrderBy(m => m.Tipo).ThenBy(m => m.Nome)
                .Select(m => new ModeloDeTextoNaTela(m.Id, m.Tipo, m.Nome, m.Texto, Compartilhado: true, DaClinica: true)).ToList();
        }

        private Task<ResultadoDaAcao> SalvarDaClinica(Guid? modeloId, ModeloDeTextoInformado modelo) => FazerNaClinica(() =>
        {
            var texto = modelo.Texto is null ? null : MarcadoresDoDocumento.SemChaves(modelo.Texto);
            if (modeloId is { } id)
            {
                if (!banco.DaClinica.TryGetValue(id, out var m) || !m.Ativo) return ResultadoDaAcao.Recusado("Modelo não encontrado: recarregue a tela.");
                m.Alterar(modelo.Nome, texto, (string.IsNullOrWhiteSpace(usuario.Nome) ? "Gestão" : usuario.Nome), relogio.Agora);
                return ResultadoDaAcao.Feito("Modelo da clínica salvo", m.Id);
            }

            var novo = ModeloDaClinica.Criar(modelo.Tipo, modelo.Nome, texto, (string.IsNullOrWhiteSpace(usuario.Nome) ? "Gestão" : usuario.Nome), relogio.Agora);
            banco.DaClinica[novo.Id] = novo;
            return ResultadoDaAcao.Feito("Modelo da clínica salvo", novo.Id);
        });

        private Task<ResultadoDaAcao> ArquivarDaClinica(Guid modeloId) => FazerNaClinica(() =>
        {
            if (!banco.DaClinica.TryGetValue(modeloId, out var m)) return ResultadoDaAcao.Recusado("Modelo não encontrado: recarregue a tela.");
            m.Arquivar((string.IsNullOrWhiteSpace(usuario.Nome) ? "Gestão" : usuario.Nome), relogio.Agora);
            return ResultadoDaAcao.Feito("Modelo da clínica arquivado");
        });

        private Task<ResultadoDaAcao> FazerNaClinica(Func<ResultadoDaAcao> acao)
        {
            if (!CuidaDaClinica) return Task.FromResult(ResultadoDaAcao.Recusado("Os modelos da clínica são da gestão (Master e Gerente)."));
            try
            {
                return Task.FromResult(acao());
            }
            catch (RegraVioladaException e)
            {
                return Task.FromResult(Recusa(e));
            }
        }
    }
}
