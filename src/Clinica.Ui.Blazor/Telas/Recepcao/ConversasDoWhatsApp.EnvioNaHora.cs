using Clinica.Application.Abstracoes;
using Clinica.Application.Servicos;
using Clinica.Crm.Contracts;
using Clinica.Domain.Entities;
using Clinica.Ui.Blazor.Hospedagem;
using Microsoft.Extensions.DependencyInjection;

namespace Clinica.Ui.Blazor.Telas;

/// <summary>
/// O ENVIO NA HORA (dez/2026, pedido do dono): o balão aparece no clique, com o relógio, e vira ✓/✓✓ quando o CRM devolve
/// a conversa e os webhooks da Meta chegam. A regra (o balão local, a falha, a junção pelo Id) mora em <see cref="EnvioNaHora"/>;
/// aqui só o que a tela guarda: os balões que o CRM ainda não devolveu, por conversa. Nenhuma batida nova: o que atualiza
/// o tick é a resposta do POST e a releitura que já existia.
/// </summary>
public partial class ConversasDoWhatsApp
{
    /// <summary>Os balões locais por conversa (enviando ou não enviados), até o CRM devolver a mensagem com o mesmo Id.</summary>
    private readonly Dictionary<string, List<AppMessage>> _envios = new(StringComparer.Ordinal);

    private AppMessage? EnvioLocal(string conversaId, string id)
        => _envios.TryGetValue(conversaId, out var p) ? p.FirstOrDefault(m => m.Id == id) : null;

    /// <summary>A conversa da tela com os balões locais que o CRM ainda não tem; o que ele já devolveu sai da lista.</summary>
    private ConversaDoWhatsApp ComEnvios(ConversaDoWhatsApp a)
    {
        if (a.Conversa is not { } c || !_envios.TryGetValue(c.Id, out var p)) return a;
        var restam = EnvioNaHora.AindaPendentes(c, p);
        if (restam.Count == 0) { _envios.Remove(c.Id); return a; }
        _envios[c.Id] = restam.ToList();
        return WhatsAppDaRecepcaoService.Compor(a.Dados with { Conversa = EnvioNaHora.Juntar(c, restam) }, WhatsAppDaRecepcaoService.Agora);
    }

    /// <summary>O Enviar do texto: o balão nasce já, o campo esvazia (o próximo envio tem Id novo) e o POST corre por trás.</summary>
    private async Task EnviarNaHoraAsync(ConversaDoWhatsApp c, RascunhoDaConversa r, AppConversation conversa, string texto, string id, string? citada)
    {
        if (!Exigir(Permissao.EditarAgenda, "responder pelo WhatsApp da clínica")) return;
        if (EnvioLocal(conversa.Id, id) is not null) return; // duplo clique: o mesmo envio já está a caminho
        var local = EnvioNaHora.Local(id, texto, citada, _painel?.Sessao.AgentId, WhatsAppDaRecepcaoService.Agora);
        if (!_envios.TryGetValue(conversa.Id, out var lista)) _envios[conversa.Id] = lista = [];
        lista.Add(local);
        r.Saiu();
        _popover = Popover.Nenhum;
        if (_aberta is { } a && a.Conversa?.Id == conversa.Id) { _aberta = ComEnvios(a); _rolarAoFim = true; }
        StateHasChanged();
        await MandarAsync(conversa, local);
    }

    /// <summary>"Reenviar" do balão que não chegou ao CRM: volta ao relógio e manda de novo com o MESMO Id (não duplica).</summary>
    private async Task ReenviarNaHoraAsync(AppConversation conversa, AppMessage falhou)
    {
        if (!Exigir(Permissao.EditarAgenda, "enviar de novo")) return;
        Trocar(conversa.Id, falhou with { Status = "sending", Error = null });
        await MandarAsync(conversa, falhou with { Status = "sending", Error = null });
    }

    private async Task MandarAsync(AppConversation conversa, AppMessage local)
    {
        string? erro = null;
        try
        {
            using var escopo = Escopo();
            var nova = await escopo.ServiceProvider.GetRequiredService<WhatsAppDaRecepcaoService>()
                .ResponderAsync(conversa, local.Text, null, local.Id, citada: local.ReplyToId);
            if (Descartada) return;
            // Dois envios seguidos podem voltar fora de ordem: a resposta mais VELHA não desenha por cima da mais nova
            // (o balão do 2º sumiria até a próxima releitura); ela só tira da lista o que o CRM já tem.
            if (_aberta?.Conversa is { } atual && atual.Id == nova.Id && nova.Version >= atual.Version) Recompor(nova);
            else if (_envios.TryGetValue(nova.Id, out var p)) { var restam = EnvioNaHora.AindaPendentes(nova, p); if (restam.Count == 0) _envios.Remove(nova.Id); else _envios[nova.Id] = restam.ToList(); }
        }
        catch (CrmIndisponivel ex)
        {
            Clinica.Application.Diagnostico.Registrar("Blazor — o CRM não respondeu ao envio do WhatsApp", ex);
            PerdeuLigacao(ex);
            erro = ConversasNaTela.FalhaNaEscrita(ex, "A mensagem não saiu.");
        }
        catch (Exception ex) when (ex is RecusaDoCrm or InvalidOperationException) { erro = ex.Message; }
        if (Descartada) return;
        if (erro is not null) Trocar(conversa.Id, EnvioNaHora.Falhou(local, erro));
        StateHasChanged();
    }

    /// <summary>Troca o balão local (mesmo Id) e redesenha a conversa aberta, se for ela.</summary>
    private void Trocar(string conversaId, AppMessage m)
    {
        if (!_envios.TryGetValue(conversaId, out var p)) return;
        var i = p.FindIndex(x => x.Id == m.Id);
        if (i < 0) return;
        p[i] = m;
        if (_aberta is not { Conversa: { } c } a || c.Id != conversaId) return;
        // O aviso "Sem ligação" entra no topo e empurra a conversa: rola ao fim para o "! Não enviada · Reenviar" ficar à vista.
        _rolarAoFim = true;
        _aberta = WhatsAppDaRecepcaoService.Compor(a.Dados with { Conversa = EnvioNaHora.Juntar(c with { Messages = c.Messages.Where(x => x.Id != m.Id).ToArray() }, p) },
                WhatsAppDaRecepcaoService.Agora);
    }
}
