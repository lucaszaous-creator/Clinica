using Clinica.Application.Servicos;
using Clinica.Crm.Contracts;
using FluentAssertions;
using Xunit;

namespace Clinica.Tests;

/// <summary>O envio na hora (dez/2026): o balão local, a falha e a junção pelo Id com a conversa do CRM. Dados fictícios.</summary>
public sealed class EnvioNaHoraTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 1, 16, 40, 0, TimeSpan.FromHours(-3));

    private static AppConversation Conversa(params AppMessage[] m)
        => new("c1", "Exemplo", "5522999990000", "whatsapp", "s", "Recepção", "ana", false, 3, Agora, Agora, null, "", m, [], [], [], null);

    [Fact]
    public void O_balao_local_e_de_saida_com_o_relogio_e_o_mesmo_id_do_envio()
    {
        var m = EnvioNaHora.Local("id-1", "  Bom dia!  ", "citada", "ana", Agora);
        (m.Id, m.Direction, m.Text, m.Status, m.ReplyToId, m.AgentId).Should().Be(("id-1", "out", "Bom dia!", "sending", "citada", "ana"));
        ConversasNaTela.Tick(m.Status)!.Estado.Should().Be(EstadoDaEntrega.Enviando);
        var falhou = EnvioNaHora.Falhou(m, "O CRM não respondeu.");
        ConversasNaTela.PedeTentarDeNovo(falhou, [falhou]).Should().BeTrue("vira o \"! Não enviada · Reenviar\"");
        falhou.Text.Should().Be("Bom dia!", "o texto não se perde");
    }

    [Fact]
    public void A_mensagem_do_CRM_substitui_a_local_pelo_id_e_a_que_falta_fica_no_fim()
    {
        var recebida = new AppMessage("r1", "in", "Oi", "TEXT", null, Agora.AddMinutes(-5), "received");
        var a = EnvioNaHora.Local("a", "primeira", null, "ana", Agora);
        var b = EnvioNaHora.Local("b", "segunda", null, "ana", Agora.AddSeconds(2));
        var doCrm = a with { Status = "accepted" };

        var juntada = EnvioNaHora.Juntar(Conversa(recebida, doCrm), [a, b]);

        juntada.Messages.Select(m => (m.Id, m.Status)).Should().Equal(("r1", "received"), ("a", "accepted"), ("b", "sending"));
        EnvioNaHora.AindaPendentes(juntada with { Messages = [recebida, doCrm] }, [a, b]).Select(m => m.Id).Should().Equal("b");
        var semPendente = Conversa(recebida);
        EnvioNaHora.Juntar(semPendente, []).Should().BeSameAs(semPendente);
    }
}
