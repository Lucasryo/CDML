using CDML.Aplicacao.Portas;

namespace CDML.Integracoes.Calendario;

/// <summary>
/// Feriados estaduais e municipais, que são cadastro da clínica (cada cidade tem os seus). Quem
/// integra liga a implementação que lê o cadastro; por padrão não há nenhum. Precisa responder
/// rápido e sem rede: o calendário pergunta ano a ano.
/// </summary>
public interface IFeriadosLocais
{
    IReadOnlyList<Feriado> DoAno(int ano);
}

/// <summary>Padrão: nenhum feriado local cadastrado.</summary>
public sealed class SemFeriadosLocais : IFeriadosLocais
{
    public IReadOnlyList<Feriado> DoAno(int ano) => [];
}

/// <summary>Os feriados locais do cadastro da clínica (financeiro), já em memória: o calendário pergunta sem ir ao banco.</summary>
public sealed class FeriadosLocaisDoCadastro(CDML.Aplicacao.Financeiro.IFeriadosLocaisCadastrados cadastro) : IFeriadosLocais
{
    public IReadOnlyList<Feriado> DoAno(int ano) => cadastro.DoAno(ano);
}
