/* CDML · Movimento: números, dinheiro e menu (D1–D5, E3, E4) · window.cdmlAnima.numeros
   JS puro com a Web Animations API, chamado pelo Blazor (IJSRuntime). Regras:
   - Todo tempo e toda curva vêm dos tokens do CSS (--mov-*, --curva-*): com "reduzir movimento" eles valem zero e nada
     se move. Nenhum número de tempo escrito aqui.
   - O Blazor nunca briga com o JS pelo mesmo DOM: o que gira ou conta é uma CÓPIA (aria-hidden) posta no lugar do
     original enquanto dura; no fim a cópia sai e fica o que o Blazor desenhou. Sem este arquivo, a tela já está certa.
   - "Primeira carga da tela": uma visita é o tempo em um mesmo caminho; antes de a pessoa tocar na tela (clique ou
     tecla), o número conta. Depois de tocar (trocar aba, período, filtro), não conta mais. Nada em laço.
   E4 (marca-texto de "O sistema notou") e D4 (barra que enche) moram só no CSS: não precisam daqui. */
(function () {
  'use strict';
  var raiz = document.documentElement;

  function token(nome) { return getComputedStyle(raiz).getPropertyValue(nome).trim(); }
  /** Duração de um token de movimento, em ms. Vale zero com "reduzir movimento" (o CSS zera os tokens). */
  function ms(nome) {
    var v = token(nome);
    if (!v) return 0;
    if (v.slice(-2) === 'ms') return parseFloat(v) || 0;
    if (v.slice(-1) === 's') return (parseFloat(v) || 0) * 1000;
    return parseFloat(v) || 0;
  }
  function curva(nome) { return token(nome) || 'ease'; }
  function reduz() {
    return (window.matchMedia && matchMedia('(prefers-reduced-motion: reduce)').matches) || raiz.getAttribute('data-movimento') === 'reduzido';
  }
  function fim(animacao) { return animacao.finished.then(function () { }, function () { }); }
  function espera(t) { return new Promise(function (r) { setTimeout(r, t); }); }
  function brl(v) { return v.toLocaleString('pt-BR', { minimumFractionDigits: 2, maximumFractionDigits: 2 }); }

  /* ---------- a visita: primeira carga da tela ---------- */
  var visita = { caminho: location.pathname, tocou: false, vistos: {} };
  function visitaAtual() {
    if (location.pathname !== visita.caminho) visita = { caminho: location.pathname, tocou: false, vistos: {} };
    return visita;
  }
  function tocou(e) { if (e.isTrusted) visitaAtual().tocou = true; }
  document.addEventListener('pointerdown', tocou, true);
  document.addEventListener('keydown', tocou, true);

  /* ---------- leitor de tela: o valor final, uma vez ---------- */
  var anuncio = null, fila = [], vez = 0;
  /** Junta os valores finais que mudaram com a mesma ação numa frase só, dita uma vez. */
  function anunciar(texto) {
    if (!texto) return;
    if (!anuncio || !document.body.contains(anuncio)) {
      anuncio = document.createElement('div');
      anuncio.className = 'so-leitor';
      anuncio.setAttribute('aria-live', 'polite');
      anuncio.setAttribute('data-anima-anuncio', '');
      document.body.appendChild(anuncio);
    }
    if (fila.indexOf(texto) < 0) fila.push(texto);
    clearTimeout(vez);
    vez = setTimeout(function () { anuncio.textContent = fila.join('. ') + '.'; fila = []; }, ms('--mov-320'));
  }

  /* ---------- a cópia que se move no lugar do original ---------- */
  var emCurso = new WeakMap();   // elemento → função que encerra o movimento dele

  function encerrar(el) { var f = emCurso.get(el); if (f) f(); }

  function partes(el) {
    return Array.prototype.filter.call(el.children, function (c) {
      return !c.classList.contains('anima-copia') && !c.classList.contains('anima-delta');
    });
  }

  function primeiraClasse(el) { return (el.className && typeof el.className === 'string') ? el.className.split(' ')[0] : ''; }

  /** Põe a cópia no lugar: o original some (display: none pelo CSS) e a cópia, em linha, ocupa o mesmo espaço. */
  function vestir(el, copia) {
    copia.classList.add('anima-copia');
    copia.setAttribute('aria-hidden', 'true');
    el.appendChild(copia);
    el.setAttribute('data-anima-numero', '');
  }
  function despir(el, copia) {
    if (copia.parentNode) copia.parentNode.removeChild(copia);
    el.removeAttribute('data-anima-numero');
  }

  function textoFinal(el) {
    var t = partes(el).map(function (p) {
      return p.classList.contains('valor__moeda') ? p.textContent + ' ' : p.textContent;
    }).join('').trim();
    var bloco = el.closest('.indicador, .destaque');
    var rotulo = bloco && bloco.querySelector('.indicador__rotulo, .destaque__rotulo');
    return (rotulo ? rotulo.textContent.trim() + ': ' : '') + t;
  }

  /* ================= D1 · o número conta ao chegar ================= */
  /**
   * D035 (dossiê, 20/11): o número NUNCA mostra um zero falso. A contagem de zero até o valor deixava "R$ 0,00" na tela por
   * 1 a 4 s (o servidor já tinha desenhado o valor certo; o circuito chega depois e recomeçava do zero). Agora o valor que
   * chega pronto fica parado; o movimento de número fica só para quando ele MUDA na tela (odômetro, mudar()).
   * A assinatura continua (Valor.razor chama), para não quebrar quem usa.
   */
  function contar(el, alvo, chave) {
    return;
  }

  /** (A contagem antiga, mantida só como referência do desenho; não é chamada.) */
  function contarDoZero(el, alvo, chave) {
    if (!el || reduz()) return;
    var v = visitaAtual();
    if (v.tocou) return;
    if (chave) { if (v.vistos['valor:' + chave]) return; v.vistos['valor:' + chave] = true; }
    var duracao = ms('--mov-800');
    if (!duracao) return;
    encerrar(el);

    var copia = document.createElement('span');
    var inteiro = null, cent = null;
    partes(el).forEach(function (p) {
      var c = document.createElement('span');
      c.className = p.className;
      c.textContent = p.textContent;
      if (p.classList.contains('valor__int')) inteiro = c;
      if (p.classList.contains('valor__cent')) cent = c;
      copia.appendChild(c);
    });
    if (!inteiro) return;
    vestir(el, copia);

    // O passo segue a curva do token: uma animação "muda" dá o progresso já com a curva.
    var relogio = copia.animate([{ opacity: 1 }, { opacity: 1 }], { duration: duracao, easing: curva('--curva-dado') });
    var quadro = 0, acabou = false;
    function escreve(k) {
      var partesDoValor = brl(Math.abs(alvo) * k).split(',');
      inteiro.textContent = partesDoValor[0];
      if (cent) cent.textContent = ',' + partesDoValor[1];
    }
    function terminar() {
      if (acabou) return;
      acabou = true;
      cancelAnimationFrame(quadro);
      relogio.cancel();
      despir(el, copia);
      emCurso.delete(el);
    }
    function passo() {
      if (acabou) return;
      var t = relogio.effect.getComputedTiming();
      var k = t.progress == null ? 1 : t.progress;
      escreve(k);
      if (relogio.playState === 'finished' || k >= 1) { terminar(); return; }
      quadro = requestAnimationFrame(passo);
    }
    escreve(0);
    emCurso.set(el, terminar);
    relogio.finished.then(terminar, function () { });
    quadro = requestAnimationFrame(passo);
  }

  /* ================= D2 · valor que muda no lugar (odômetro) + D3 · de onde veio ================= */
  function digitos(texto) { return texto.replace(/\D/g, ''); }

  /**
   * Monta a cópia em que só os dígitos que mudaram são colunas de 0 a 9. `antigas`: [[classe, texto], ...] das partes
   * como estavam antes. Os dígitos se alinham pela direita (999 → 1.000 cria a coluna nova à esquerda, vinda do zero).
   */
  function montarOdometro(el, antigas) {
    var copia = document.createElement('span');
    var colunas = [];
    var total = 0;
    var porParte = partes(el).map(function (p) {
      var antes = (antigas || []).filter(function (a) { return a[0] === primeiraClasse(p); })[0];
      return { p: p, antes: digitos(antes ? antes[1] : p.textContent), agora: digitos(p.textContent) };
    });
    porParte.forEach(function (x) { total += x.agora.length; });
    var posicao = 0;   // índice do dígito no número inteiro, da esquerda
    porParte.forEach(function (x) {
      var c = document.createElement('span');
      c.className = x.p.className;
      var k = 0;
      var texto = x.p.textContent;
      for (var i = 0; i < texto.length; i++) {
        var ch = texto[i];
        if (!/\d/.test(ch)) { c.appendChild(document.createTextNode(ch)); continue; }
        var daDireita = x.agora.length - 1 - k;
        var velhoCh = x.antes.length - 1 - daDireita >= 0 ? x.antes[x.antes.length - 1 - daDireita] : null;
        var novo = +ch, velho = velhoCh == null ? 0 : +velhoCh;
        k++;
        if (velhoCh != null && velho === novo) { c.appendChild(document.createTextNode(ch)); posicao++; continue; }
        var d = document.createElement('span'); d.className = 'anima-d';
        var fantasma = document.createElement('span'); fantasma.className = 'anima-d__fantasma'; fantasma.textContent = ch;
        var col = document.createElement('span'); col.className = 'anima-d__col';
        for (var n = 0; n < 10; n++) { var s = document.createElement('span'); s.textContent = n; col.appendChild(s); }
        col.style.transform = 'translateY(' + (-velho * 10) + '%)';
        d.appendChild(fantasma); d.appendChild(col); c.appendChild(d);
        colunas.push({ col: col, de: velho, para: novo, daDireita: total - 1 - posicao });
        posicao++;
      }
      copia.appendChild(c);
    });
    return { copia: copia, colunas: colunas };
  }

  /**
   * O total que já estava na tela mudou por uma ação (recebimento, baixa, glosa, estorno). `antigas`: as partes de
   * antes; `delta`: o "+ R$ X" que a ação somou, já escrito pela tela a partir do resultado do serviço (ou nulo).
   * O valor final é anunciado ao leitor de tela uma vez, no fim.
   */
  async function mudar(el, antigas, delta) {
    if (!el) return;
    encerrar(el);
    var texto = textoFinal(el);
    if (reduz() || !ms('--mov-200')) { anunciar(texto); return; }

    var parado = false, chip = null, copia = null, animacoes = [];
    function terminar() {
      if (parado) return;
      parado = true;
      animacoes.forEach(function (a) { a.cancel(); });
      if (copia) despir(el, copia);
      if (chip && chip.parentNode) chip.parentNode.removeChild(chip);
      el.removeAttribute('data-anima-delta');
      emCurso.delete(el);
    }
    emCurso.set(el, terminar);

    // A cópia entra já com os números de antes: o total só muda quando as colunas giram.
    var o = montarOdometro(el, antigas);
    if (o.colunas.length > 0) { copia = o.copia; vestir(el, copia); }

    // D3: o valor que entrou aparece ao lado do total e sobe um pouco (320 ms).
    if (delta) {
      chip = document.createElement('span');
      chip.className = 'anima-delta';
      chip.setAttribute('aria-hidden', 'true');
      chip.textContent = delta;
      el.setAttribute('data-anima-delta', '');
      el.appendChild(chip);
      // Ao lado do total; se ali ele sairia da caixa (número largo, última coluna), vai para baixo do número.
      var caixa = el.closest('.indicador, .destaque, .cartao, td, li');
      if (caixa && chip.getBoundingClientRect().right > caixa.getBoundingClientRect().right) chip.classList.add('anima-delta--abaixo');
      var entra = chip.animate([{ opacity: 0, transform: 'translateY(' + (token('--desloca-8') || '0px') + ')' }, { opacity: 1, transform: 'none' }],
        { duration: ms('--mov-320'), easing: curva('--curva-entrada'), fill: 'both' });
      animacoes.push(entra);
      await fim(entra);
      if (parado) return;
    }

    // D2: só os que mudaram giram, da direita para a esquerda (200 ms cada, um atraso de escalonar entre eles).
    if (copia) {
      var passo = ms('--mov-escalonar');
      var giros = o.colunas.map(function (c) {
        var a = c.col.animate([{ transform: 'translateY(' + (-c.de * 10) + '%)' }, { transform: 'translateY(' + (-c.para * 10) + '%)' }],
          { duration: ms('--mov-200'), delay: c.daDireita * passo, easing: curva('--curva-padrao'), fill: 'both' });
        animacoes.push(a);
        return fim(a);
      });
      await Promise.all(giros);
      if (parado) return;
      despir(el, copia);
      copia = null;
    }
    anunciar(texto);

    // D3: parado o tempo de ler, e some subindo (160 ms).
    if (chip) {
      await espera(ms('--mov-espera'));
      if (parado) return;
      var sai = chip.animate([{ opacity: 1, transform: 'none' }, { opacity: 0, transform: 'translateY(-' + (token('--desloca-8') || '0px') + ')' }],
        { duration: ms('--mov-160'), easing: curva('--curva-saida'), fill: 'both' });
      animacoes.push(sai);
      await fim(sai);
    }
    terminar();
  }

  /* ================= D5 · a linha se desenha ================= */
  /**
   * A linha do realizado se desenha (800 ms, curva de dado), a área surge junto, e o ponto final entra no fim (160 ms,
   * mola). O previsto, tracejado, não se move. Uma vez por gráfico em cada visita à tela (`chave`: o que ele mostra).
   */
  function desenharLinha(svg, chave) {
    if (!svg || reduz()) return;
    var v = visitaAtual();
    var k = 'linha:' + (chave || svg.getAttribute('aria-label') || '');
    if (v.vistos[k]) return;
    v.vistos[k] = true;
    var dado = ms('--mov-800');
    if (!dado) return;
    var linha = svg.querySelector('[data-anima-linha="realizado"]');
    if (!linha) return;
    linha.animate([{ strokeDasharray: '1', strokeDashoffset: 1 }, { strokeDasharray: '1', strokeDashoffset: 0 }],
      { duration: dado, easing: curva('--curva-dado') });
    var area = svg.querySelector('[data-anima-linha="area"]');
    if (area) area.animate([{ opacity: 0 }, { opacity: getComputedStyle(area).opacity }], { duration: dado, easing: curva('--curva-dado') });
    var ponto = svg.querySelector('[data-anima-linha="ponto"]');
    if (ponto) {
      ponto.animate([{ transform: 'scale(0)' }, { transform: 'scale(1)' }],
        { duration: ms('--mov-160'), delay: dado, easing: curva('--curva-mola'), fill: 'backwards' });
    }
    var etiqueta = svg.querySelector('[data-anima-linha="etiqueta"]');
    if (etiqueta) {
      etiqueta.animate([{ opacity: 0 }, { opacity: 1 }], { duration: ms('--mov-160'), delay: dado, easing: curva('--curva-entrada'), fill: 'backwards' });
    }
  }

  /* ================= E3 · o menu avisa que chegou algo ================= */
  function trocarNumero(caixa, numero, de, subiu) {
    var sentido = subiu ? 1 : -1;
    var dur = ms('--mov-160');
    if (de > 0) {
      var velho = document.createElement('span');
      velho.className = 'anima-conta-velho';
      velho.setAttribute('aria-hidden', 'true');
      velho.textContent = de.toLocaleString('pt-BR');
      caixa.appendChild(velho);
      var sai = velho.animate([{ transform: 'none', opacity: 1 }, { transform: 'translateY(' + (-100 * sentido) + '%)', opacity: 0 }],
        { duration: dur, easing: curva('--curva-padrao'), fill: 'both' });
      fim(sai).then(function () { if (velho.parentNode) velho.parentNode.removeChild(velho); });
    }
    return fim(numero.animate([{ transform: 'translateY(' + (100 * sentido) + '%)', opacity: 0 }, { transform: 'none', opacity: 1 }],
      { duration: dur, easing: curva('--curva-padrao') }));
  }

  function pulsar(el) {
    var cor = token('--cor-hoje-vivo') || 'currentColor';
    el.animate([{ boxShadow: '0 0 0 0 ' + cor, opacity: 1 }, { boxShadow: '0 0 0 ' + (token('--esp-8') || '0px') + ' transparent', opacity: 1 }],
      { duration: ms('--mov-320'), easing: curva('--curva-saida') });
  }

  /**
   * As contagens do menu mudaram entre duas leituras. Cada mudança: { chave, de, para, modulo }. `modulo` = é o ponto do
   * trilho (sem número). Subiu: o número troca subindo (160 ms) e o contorno pulsa UMA vez (320 ms). Desceu: só troca.
   */
  function contadores(mudancas) {
    if (!mudancas || reduz() || !ms('--mov-160')) return;
    mudancas.forEach(function (m) {
      var subiu = m.para > m.de;
      if (m.modulo) {
        var ponto = document.querySelector('[data-pendentes="' + CSS.escape(m.chave) + '"]');
        if (ponto && subiu) pulsar(ponto);
        return;
      }
      var caixa = document.querySelector('[data-conta="' + CSS.escape(m.chave) + '"]');
      var numero = caixa && caixa.querySelector('[data-conta-n]');
      if (!numero) return;
      trocarNumero(caixa, numero, m.de, subiu).then(function () { if (subiu) pulsar(caixa); });
    });
  }

  window.cdmlAnima = window.cdmlAnima || {};
  window.cdmlAnima.numeros = { contar: contar, mudar: mudar, desenharLinha: desenharLinha, contadores: contadores };
})();
