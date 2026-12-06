using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Consultorio.Modelos;
using CDML.Web.Telas.Consultorio.Evolucoes;

namespace CDML.Web.Telas.Consultorio;

/// <summary>
/// O modelo da evolução no atendimento (dono, 06/12/2026; docs/decisoes/modelos-de-evolucao.md): "Usar modelo" pede ao motor o
/// texto pronto para este paciente (a chave antiga vira o dado, ou lacuna; nunca chave crua) e leva o cursor à primeira lacuna;
/// "Salvar como modelo" relê a lista do "Usar modelo". Arquivo à parte: a Atendimento.razor não cresce.
/// </summary>
public partial class Atendimento
{
    private ModeloDaEvolucaoNoCampo? _modeloNoCampo;

    private async Task UsarModeloDaEvolucaoAsync(ModeloDaEvolucaoNaTela modelo)
    {
        // O sinal digitado há pouco ainda pode estar na pausa do salvamento: grava antes, para o modelo o encontrar.
        if (_pendente) await SalvarEvolucaoAsync();
        var r = await Evolucoes.UsarModeloAsync(Id, modelo.Id);
        if (!r.Resultado.Ok || r.Pronto is not { } pronto)
        {
            Notificacoes.Erro(r.Resultado.FraseSemCampo);
            return;
        }

        Mudou(() => _ev.Texto = pronto.Texto);
        _veioDeModelo = true;
        var uso = ModelosDaEvolucao.FraseDoUso(pronto.PreenchidasComSinais, pronto.Lacunas);
        Notificacoes.Sucesso(uso is null ? $"Modelo \"{pronto.Nome}\" no texto." : $"Modelo \"{pronto.Nome}\" no texto: {uso}.{(pronto.Lacunas > 0 ? " F2 vai à próxima." : null)}");
        if (pronto.Lacunas > 0) _modeloNoCampo?.IrAPrimeiraLacuna();
    }

    private async Task RelerModelosDaEvolucaoAsync()
    {
        // O modelo já foi gravado (o aviso disse): sem conseguir reler, a lista do "Usar modelo" fica como estava até abrir de novo.
        try { _modelosDaEvolucao = await Evolucoes.ModelosAsync(); }
        catch (Exception ex) when (ex is not OperationCanceledException) { Notificacoes.Erro("O modelo foi salvo, mas a lista do \"Usar modelo\" não foi relida: abra o atendimento de novo."); }
    }
}
