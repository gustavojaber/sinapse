// Teste de ponta a ponta: abre o Sinapse.exe de verdade e o controla pelo WebView2.
// ATENÇÃO: usa a pasta de dados real (%APPDATA%\Sinapse). Rode só em máquina descartável, como a do GitHub Actions.
// Uso: node teste.mjs <caminho do Sinapse.exe> <pasta das capturas>

import assert from "node:assert/strict";
import {spawn, execFileSync} from "node:child_process";
import fs from "node:fs";
import path from "node:path";
import {chromium} from "playwright-core";

if(!process.env.CI) throw new Error("Este teste mexe nos dados do Sinapse. Rode só no CI.");
const [exe, capturas] = process.argv.slice(2);
fs.mkdirSync(capturas, {recursive: true});
const pasta = path.join(process.env.APPDATA, "Sinapse"), dados = path.join(pasta, "dados.json");
const ler = () => JSON.parse(fs.readFileSync(dados, "utf8"));
const log = () => fs.existsSync(path.join(pasta, "notificacoes.log")) ? fs.readFileSync(path.join(pasta, "notificacoes.log"), "utf8") : "";
const ps = cmd => execFileSync("powershell", ["-NoProfile", "-Command", cmd], {encoding: "utf8"}).trim();
const ok = nome => console.log("✓ " + nome);

async function ate(nome, f, ms = 15000){
  const fim = Date.now() + ms; let erro;
  while(Date.now() < fim){ try{ const r = await f(); if(r) return r; }catch(e){ erro = e; } await new Promise(r => setTimeout(r, 150)); }
  throw new Error("Tempo esgotado: " + nome + (erro ? " (" + erro.message + ")" : ""));
}

async function abrir(){
  const proc = spawn(exe, [], {env: {...process.env, WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS: "--remote-debugging-port=9333"}});
  const nav = await ate("WebView2 responder", () => chromium.connectOverCDP("http://127.0.0.1:9333"), 40000);
  const pagina = await ate("página abrir", () => nav.contexts()[0].pages().find(p => p.url().startsWith("https://sinapse.example/")));
  await pagina.waitForFunction(() => document.readyState === "complete" && typeof window.SinapseOpenTask === "function");
  const erros = []; pagina.on("pageerror", e => erros.push(e.message));
  return {proc, nav, pagina, erros};
}

async function fechar(a){
  const saiu = new Promise(r => a.proc.once("exit", r));
  assert.equal(ps(`(Get-Process -Id ${a.proc.pid}).CloseMainWindow()`), "True");
  await Promise.race([saiu, new Promise((_, r) => setTimeout(() => r(new Error("o app não fechou")), 10000))]);
  await a.nav.close().catch(() => {});
}

let a = await abrir();
try{
  assert.deepEqual(await a.pagina.evaluate(() => [NATIVE, WIN]), [true, true]);
  ok("a página reconhece o app do Windows");

  assert.equal(await a.pagina.evaluate(() => $("dotsZoom").title), "Voltar a 100% (Ctrl+0)");
  assert.equal(await a.pagina.evaluate(() => [...document.querySelectorAll("[title],.appk")].filter(e => /[⌘⌥⇧]/.test(e.title + e.textContent)).length), 0);
  ok("atalhos aparecem com Ctrl/Alt/Shift");

  // Uma task com lembrete para amanhã e outra para hoje
  await a.pagina.evaluate(() => {
    const d = new Date(Date.now() + 86400000);
    tasks.push(normTask({id: "teste-win", groupId: groups[0].id, title: "Ação às 10h — ✓", due: isoDate(d), time: "10:00"}));
    tasks.push(normTask({id: "teste-hoje", groupId: groups[0].id, title: "Para hoje", due: isoDate(new Date())}));
    persist();
  });
  await ate("dados.json", () => ler().tasks.some(t => t.title === "Ação às 10h — ✓"));
  assert.equal(fs.readdirSync(path.join(pasta, "Backups")).filter(f => /^sinapse-\d{4}-\d\d-\d\d\.json$/.test(f)).length, 1);
  ok("salva em dados.json e no backup do dia");

  await ate("agendamento", () => /[1-9]\d* lembrete\(s\) agendado/.test(log()));
  assert.ok(!/falha/.test(log()), log());
  ok("lembretes agendados no Windows");

  await a.pagina.evaluate(() => native({type: "testNotification"}));
  await ate("aviso de teste", () => /aviso enviado/.test(log()));
  ok("notificação de teste enviada");
  await new Promise(r => setTimeout(r, 1200));
  const tela = path.resolve(capturas, "tela.png");
  ps(`Add-Type -AssemblyName System.Windows.Forms,System.Drawing; $b=[Windows.Forms.Screen]::PrimaryScreen.Bounds; $i=New-Object Drawing.Bitmap $b.Width,$b.Height; [Drawing.Graphics]::FromImage($i).CopyFromScreen(0,0,0,0,$i.Size); $i.Save('${tela}')`);

  for(const app of ["notes", "finance", "dots"]){
    await a.pagina.evaluate(x => setApp(x), app);
    await a.pagina.waitForTimeout(900);
    await a.pagina.screenshot({path: path.join(capturas, app + ".png")});
  }
  await a.pagina.evaluate(() => setApp("notes"));
  ok("Notes, Finance e Dots abrem");

  // Segunda abertura não cria outra janela
  const segunda = spawn(exe, []);
  const codigo = await Promise.race([new Promise(r => segunda.once("exit", r)), new Promise(r => setTimeout(() => r("ainda aberta"), 10000))]);
  assert.equal(codigo, 0);
  ok("abrir de novo reaproveita a janela");

  // Fechar logo depois de uma mudança não pode perder nada
  await a.pagina.evaluate(() => { byId("teste-win").title = "Mudou antes de fechar"; });
  assert.deepEqual(a.erros, []);
  await fechar(a);
  assert.ok(ler().tasks.some(t => t.title === "Mudou antes de fechar"));
  ok("salva ao fechar");

  a = await abrir();
  assert.equal(await a.pagina.evaluate(() => byId("teste-win").title), "Mudou antes de fechar");
  ok("reabre com os dados salvos");
  await a.pagina.evaluate(() => window.SinapseCompleteTask("teste-win"));
  await ate("concluir", () => ler().tasks.find(t => t.id === "teste-win").done);
  assert.deepEqual(a.erros, []);
  await fechar(a);
  assert.ok(!/falha/.test(log()), log());
  ok("concluir pela notificação");
}catch(e){
  console.error(log());
  a.proc.kill();
  throw e;
}
process.exit(0);
