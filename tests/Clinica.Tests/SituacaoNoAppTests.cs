using Clinica.Application.Servicos;
using Clinica.Crm.Contracts;
using Xunit;

namespace Clinica.Tests;

/// <summary>
/// "Resolvido / Não resolvido" e a janela fechada no app (dez/2026, opção A do dono): a aba vem do CRM (InboxState) e, num
/// CRM antigo, da mesma regra calculada; a pílula filtra dentro da aba; "Tudo" saiu. Dados fictícios.
/// </summary>
public sealed class SituacaoNoAppTests
{
    static readonly DateTimeOffset Agora = new(2026, 12, 1, 15, 0, 0, TimeSpan.Zero);

    static AppConversationSummary Linha(string id, string? estado = null, DateTimeOffset? resolvida = null, double horasSemPaciente = 1,
        string canal = "whatsapp", bool fechada = false, string? dono = null, string? motivo = null, int naoLidas = 0)
        => new(id, "Paciente " + id, "5522988887777", canal, "remetente", "Recepção", dono, fechada, 1, Agora, Agora.AddHours(-horasSemPaciente),
            null, "", naoLidas, "Oi", false, false, null, null, InboxState: estado, ResolvedAt: resolvida, ResolvedReason: motivo);

    [Fact]
    public void A_aba_vem_do_CRM_e_num_CRM_antigo_a_regra_e_a_mesma()
    {
        Assert.Equal(SituacaoDaConversa.Resolvidas, ConversasNaTela.Situacao(Linha("a", "resolved"), Agora));
        Assert.Equal(SituacaoDaConversa.JanelaFechada, ConversasNaTela.Situacao(Linha("b", "window-closed"), Agora));
        Assert.Equal(SituacaoDaConversa.AAtender, ConversasNaTela.Situacao(Linha("c", "attend", horasSemPaciente: 30), Agora));
        // Sem InboxState (CRM antigo): resolvida pela data; senão janela pelas 24 h do WhatsApp; SMS não tem janela.
        Assert.Equal(SituacaoDaConversa.Resolvidas, ConversasNaTela.Situacao(Linha("d", resolvida: Agora), Agora));
        Assert.Equal(SituacaoDaConversa.JanelaFechada, ConversasNaTela.Situacao(Linha("e", horasSemPaciente: 25), Agora));
        Assert.Equal(SituacaoDaConversa.AAtender, ConversasNaTela.Situacao(Linha("f", horasSemPaciente: 25, canal: "sms"), Agora));
    }

    [Fact]
    public void As_abas_contam_e_o_selo_diz_agendado_resolvido_ou_janela()
    {
        var lista = new[] { Linha("a", "resolved"), Linha("b", "resolved", motivo: "scheduled"), Linha("c", "window-closed"), Linha("d", "attend") };
        Assert.Equal(new ContagemDaSituacao(1, 2, 1), ConversasNaTela.Contar(lista, Agora));
        Assert.Equal(("Resolvido", "sucesso"), ConversasNaTela.SeloDaSituacao(lista[0], Agora));
        Assert.Equal(("Agendado", "sucesso"), ConversasNaTela.SeloDaSituacao(lista[1], Agora));
        Assert.Equal(("Janela fechada", "neutro"), ConversasNaTela.SeloDaSituacao(lista[2], Agora));
        Assert.Null(ConversasNaTela.SeloDaSituacao(lista[3], Agora));
        Assert.Equal(["A atender", "Resolvidos", "Janela fechada"], Enum.GetValues<SituacaoDaConversa>().Select(ConversasNaTela.Rotulo));
    }

    [Fact]
    public void A_pilula_filtra_dentro_da_aba_e_minhas_acha_a_resolvida_concluida()
    {
        var lista = new[]
        {
            Linha("aberta", "attend", dono: "ana", naoLidas: 2),
            Linha("resolvida", "resolved", fechada: true, dono: "ana"), // marcar Resolvido conclui no CRM
            Linha("outra", "attend", dono: "bia"),
        };
        Assert.Equal(["aberta", "outra"], ConversasNaTela.Filtrar(lista, FiltroDasConversas.Todas, "ana", situacao: SituacaoDaConversa.AAtender, agora: Agora).Select(c => c.Id).Order());
        Assert.Equal(["aberta"], ConversasNaTela.Filtrar(lista, FiltroDasConversas.Todas, "ana", soNaoLidas: true, situacao: SituacaoDaConversa.AAtender, agora: Agora).Select(c => c.Id));
        Assert.Equal(["resolvida"], ConversasNaTela.Filtrar(lista, FiltroDasConversas.Minhas, "ana", situacao: SituacaoDaConversa.Resolvidas, agora: Agora).Select(c => c.Id));
        Assert.Equal(3, ConversasNaTela.Filtrar(lista, FiltroDasConversas.Todas, "ana").Count); // sem aba: a lista inteira, como antes
        Assert.Equal(1, ConversasNaTela.Contagens(lista, "ana", SituacaoDaConversa.Resolvidas, Agora).Minhas);
    }

    [Fact]
    public void Tudo_saiu_das_pilulas_e_sem_confirmacao_e_o_relogio()
    {
        Assert.DoesNotContain(ConversasNaTela.Pilulas, p => p.Rotulo == "Tudo");
        Assert.Equal(["Não lidas", "Minhas", "Sem resposta"], ConversasNaTela.Pilulas.Select(p => p.Rotulo));
        Assert.Equal(EstadoDaEntrega.Enviando, ConversasNaTela.Tick("uncertain")!.Estado);
        Assert.Null(ConversasNaTela.ErroDaEntrega(ConversasNaTela.Tick("uncertain"), "Resposta inconclusiva da Meta."));
        Assert.NotNull(ConversasNaTela.ErroDaEntrega(ConversasNaTela.Tick("failed"), "A Meta não confirmou o envio."));
    }
}
