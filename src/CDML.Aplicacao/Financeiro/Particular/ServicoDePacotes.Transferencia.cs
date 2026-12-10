using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Financeiro.Particular;

/// <summary>
/// v118 (A4): o pacote vendido ao paciente errado passa para o paciente certo, com a conta e os pagamentos. É de quem cancela
/// pacote, só sem sessão usada e antes de sair documento no nome do primeiro: depois disso, o caminho é cancelar e vender de novo.
/// </summary>
public sealed partial class ServicoDePacotes
{
    public Task<Resultado> TransferirAsync(Guid pacoteId, Guid pacienteId, string motivo, CancellationToken ct = default) =>
        ExecutarAsync(PodeVerOCancelamento(), async () =>
        {
            var p = await Dados.PrimeiroAsync(Dados.Consultar<PacoteDoPaciente>().Where(x => x.Id == pacoteId), ct).ConfigureAwait(false)
                ?? throw new NaoEncontradoException("Pacote não encontrado.");
            var porque = PacoteDoPaciente.Motivo(motivo);
            var anteriorId = p.PacienteId;
            var usadas = await Dados.ContarAsync(Dados.Ler<ConsumoDePacote>().Where(c => c.PacoteId == p.Id && c.DevolvidoEm == null), ct).ConfigureAwait(false);
            var novo = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pacienteId && c.Tipo == TipoDeContraparte.Paciente), ct).ConfigureAwait(false)
                ?? throw new NaoEncontradoException("Escolha o paciente certo.", "paciente");
            if (!novo.Ativa || await Dados.ExisteAsync(Dados.Ler<Paciente>().Where(x => x.Id == novo.Id && x.MescladoNoId != null), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException("Este cadastro está desativado ou foi unificado com outro: escolha o cadastro em uso do paciente.", "paciente");
            }

            var anterior = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == anteriorId), ct).ConfigureAwait(false);
            p.Transferir(novo.Id, usadas);

            if (p.OrcamentoId is not null)
            {
                throw new RegraVioladaException($"Este pacote nasceu de um orçamento de {anterior?.Nome}: cancele o pacote e venda ao paciente certo.", "pacote");
            }

            var titulo = await Dados.PrimeiroAsync(Dados.Consultar<Titulo>().Where(t => t.Id == p.TituloId), ct).ConfigureAwait(false)
                ?? throw new NaoEncontradoException("A conta do pacote não foi encontrada.");
            var movimentos = await Dados.ListarAsync(Dados.Consultar<Movimento>().Where(m => m.TituloId == p.TituloId), ct).ConfigureAwait(false);
            var ids = movimentos.Select(m => m.Id).ToList();
            var comDocumento = await Dados.ContarAsync(Dados.Ler<Recibo>().Where(r => ids.Contains(r.MovimentoId) && r.CanceladoEm == null), ct).ConfigureAwait(false) > 0
                || await Dados.ContarAsync(Dados.Ler<NotaFiscalDeServico>().Where(n => ids.Contains(n.MovimentoId) && n.Situacao != SituacaoDaNfse.Cancelada), ct).ConfigureAwait(false) > 0
                || await Dados.ContarAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => r.TituloId == p.TituloId), ct).ConfigureAwait(false) > 0;
            if (comDocumento)
            {
                throw new RegraVioladaException($"Já saiu recibo, nota ou comprovante deste pacote no nome de {anterior?.Nome}: cancele o pacote e venda ao paciente certo.", "pacote");
            }

            // Mês fechado não muda de pagador (o que já foi declarado fica como foi).
            foreach (var dia in movimentos.Select(m => m.Data).Distinct())
            {
                await ConferirPeriodoAsync(dia, "pacote", ct).ConfigureAwait(false);
            }

            titulo.TransferirContraparte(novo.Id);
            movimentos.ForEach(m => m.TransferirContraparte(novo.Id));
            Auditar("pacote.transferido", nameof(PacoteDoPaciente), p.Id, $"Pacote {p.Nome} transferido de {anterior?.Nome} para {novo.Nome}", porque);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);
}
