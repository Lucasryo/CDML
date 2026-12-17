using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro.Servicos;

/// <summary>
/// Para quem sai a conta a pagar do repasse (o mês, o dia e os dois lotes, a mesma regra). Quem fecha não escolhe: se o profissional
/// ainda não tem cadastro para pagamento, o próprio fechamento liga um (o único ativo do tipo Profissional com o mesmo nome) ou cria.
/// O cadastro, a ligação, a conta e a trilha entram no mesmo salvamento do fechamento, ou nada entra.
/// </summary>
public sealed partial class ServicoDeRepasses
{
    private async Task<(Guid ContraparteId, Guid CategoriaId)> QuemRecebeECategoriaAsync(ProfissionalDaClinica profissional, Guid? categoriaDoPedido, CancellationToken ct)
    {
        var categoriaId = categoriaDoPedido ?? await CategoriaDeRepassesAsync(ct).ConfigureAwait(false)
            ?? throw new RegraVioladaException("Escolha a categoria do plano de contas para o repasse.", "categoria");
        if (profissional.ContraparteId is { } ligado)
        {
            if (await CadastroDesativadoAsync(profissional, ct).ConfigureAwait(false) is { } desativado)
            {
                throw new RegraVioladaException(desativado, "contraparte");
            }

            await ValidacaoDeCadastros.ConferirAsync(Dados, NaturezaDoTitulo.Pagar, ligado, categoriaId, null, ct).ConfigureAwait(false);
            return (ligado, categoriaId);
        }

        var cadastro = await LigarCadastroDePagamentoAsync(profissional, ct).ConfigureAwait(false);
        await ValidacaoDeCadastros.ConferirAsync(Dados, NaturezaDoTitulo.Pagar, cadastro.Id, categoriaId, null, ct, cadastro).ConfigureAwait(false);
        return (cadastro.Id, categoriaId);
    }

    /// <summary>Liga ao único cadastro ativo de profissional com o mesmo nome; sem ele (ou com mais de um), cria. Não salva.</summary>
    private async Task<Contraparte> LigarCadastroDePagamentoAsync(ProfissionalDaClinica profissional, CancellationToken ct)
    {
        // Só serve o homônimo que nenhum OUTRO profissional usa: dois profissionais com o mesmo nome são pessoas diferentes, e o
        // repasse de um nunca vai para o cadastro do outro. O banco já entrega só os cadastros de
        // profissional, ativos e livres (uma leitura por fechamento, não todos os cadastros); o EF não traduz comparação de texto sem
        // diferenciar maiúscula, então o nome se confere nesse resto pequeno.
        var nome = profissional.Nome;
        var id = profissional.Id;
        var candidatos = await Dados.ListarAsync(Dados.Ler<Contraparte>()
            .Where(c => c.Tipo == TipoDeContraparte.Profissional && c.Ativa
                && !Dados.Ler<ProfissionalDaClinica>().Any(p => p.ContraparteId == c.Id && p.Id != id)), ct).ConfigureAwait(false);
        var comEsteNome = candidatos.Where(c => string.Equals(c.Nome, nome, StringComparison.OrdinalIgnoreCase)).ToList();
        Contraparte cadastro;
        if (comEsteNome.Count == 1)
        {
            cadastro = comEsteNome[0];
        }
        else
        {
            // O cadastro do profissional não guarda CPF nem CNPJ: o documento entra depois, em Cadastros.
            cadastro = Contraparte.Criar(TipoDeContraparte.Profissional, profissional.Nome, null, Agora);
            Dados.Adicionar(cadastro);
            Auditar("contraparte.criada", nameof(Contraparte), cadastro.Id, $"Cadastro para pagamento de {cadastro.Nome} criado pelo fechamento por {Autor.Nome}");
        }

        profissional.LigarCadastroDePagamento(cadastro.Id);
        Auditar("profissional.ligado", nameof(ProfissionalDaClinica), profissional.Id, $"{profissional.Nome} ligado ao cadastro {cadastro.Nome} para receber repasses");
        return cadastro;
    }

    /// <summary>A frase do único caso que ainda trava o fechamento por cadastro: o que já está ligado foi desativado.</summary>
    private async Task<string?> CadastroDesativadoAsync(ProfissionalDaClinica profissional, CancellationToken ct)
    {
        if (profissional.ContraparteId is not { } id)
        {
            return null;
        }

        var nome = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == id && !c.Ativa).Select(c => c.Nome), ct).ConfigureAwait(false);
        return nome is null ? null : FraseCadastroDesativado(nome);
    }

    /// <summary>Entre os profissionais do lote, os que ficam de fora porque o cadastro ligado foi desativado, numa leitura só.</summary>
    private async Task<Dictionary<Guid, string>> ComCadastroDesativadoAsync(IReadOnlyCollection<Guid> profissionais, CancellationToken ct)
    {
        if (profissionais.Count == 0)
        {
            return [];
        }

        var lidos = await Dados.ListarAsync(
            from p in Dados.Ler<ProfissionalDaClinica>()
            join c in Dados.Ler<Contraparte>() on p.ContraparteId equals c.Id
            where profissionais.Contains(p.Id) && !c.Ativa
            select new { p.Id, c.Nome }, ct).ConfigureAwait(false);
        return lidos.ToDictionary(x => x.Id, x => FraseCadastroDesativado(x.Nome));
    }

    private static string FraseCadastroDesativado(string nome) =>
        $"O cadastro de {nome} para pagamento está desativado: reative em Configuração › Financeiro: cadastros › aba Clientes e fornecedores.";
}
