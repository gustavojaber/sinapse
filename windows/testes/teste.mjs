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

function fotografar(nome){
  const tela = path.resolve(capturas, nome);
  ps(`Add-Type -AssemblyName System.Windows.Forms,System.Drawing; $b=[Windows.Forms.Screen]::PrimaryScreen.Bounds; $i=New-Object Drawing.Bitmap $b.Width,$b.Height; [Drawing.Graphics]::FromImage($i).CopyFromScreen(0,0,0,0,$i.Size); $i.Save('${tela}')`);
}

function diagnostico(estado){
  console.error("Sinapse: " + estado);
  try{ fotografar("falha.png"); }catch(e){ console.error(e.message); }
  try{ console.error(ps(`Get-CimInstance Win32_Process -Filter "name='Sinapse.exe' or name='msedgewebview2.exe'" | ForEach-Object { $_.CommandLine }`)); }catch(e){}
  try{ console.error(ps(`Get-WinEvent -FilterHashtable @{LogName='Application';Level=2;StartTime=(Get-Date).AddMinutes(-3)} -ErrorAction SilentlyContinue | ForEach-Object { $_.Message }`)); }catch(e){}
}

async function abrir(){
  const proc = spawn(exe, [], {env: {...process.env, WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS: "--remote-debugging-port=9333"}});
  let saida = "aberto"; proc.once("exit", c => { saida = "saiu com " + c; });
  let nav;
  try{ nav = await ate("WebView2 responder", () => chromium.connectOverCDP("http://127.0.0.1:9333"), 25000); }
  catch(e){ diagnostico(saida); proc.kill(); throw e; }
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

const dia = n => { const d = new Date(); d.setDate(d.getDate() + n); return [d.getFullYear(), d.getMonth() + 1, d.getDate()].map(x => String(x).padStart(2, "0")).join("-"); };

let a = await abrir();
try{
  // Primeira abertura, sem dados
  const menu = await a.pagina.locator("#menu button").allTextContents();
  assert.ok(menu.includes("Mostrar a pasta de dados") && menu.includes("Enviar notificação de teste"), menu.join());
  ok("a página reconhece o app do Windows");
  assert.equal(await a.pagina.locator("#dotsZoom").getAttribute("title"), "Voltar a 100% (Ctrl+0)");
  assert.equal(await a.pagina.evaluate(() => [...document.querySelectorAll("[title],.appk")].filter(e => /[⌘⌥⇧]/.test(e.title + e.textContent)).length), 0);
  ok("atalhos aparecem com Ctrl/Alt/Shift");
  await fechar(a);
  assert.ok(ler().tasks.length > 0);
  assert.equal(fs.readdirSync(path.join(pasta, "Backups")).filter(f => /^sinapse-\d{4}-\d\d-\d\d\.json$/.test(f)).length, 1);
  ok("salva em dados.json e no backup do dia");

  // Segunda abertura, com uma task para amanhã e outra para hoje
  const d = ler(), base = {groupId: d.groups[0].id, body: "", created: Date.now(), updated: Date.now()};
  d.tasks.push({...base, id: "teste-win", title: "Ação às 10h — ✓", due: dia(1), time: "10:00"}, {...base, id: "teste-hoje", title: "Para hoje", due: dia(0)});
  fs.writeFileSync(dados, JSON.stringify(d));
  fs.rmSync(path.join(pasta, "notificacoes.log"), {force: true});
  a = await abrir();
  await a.pagina.evaluate(() => window.SinapseOpenTask("teste-win"));
  await a.pagina.waitForFunction(() => document.getElementById("noteTitle").value === "Ação às 10h — ✓");
  ok("abre com os dados salvos (e abre a task pela notificação)");

  // Mudar algo agenda os lembretes
  await a.pagina.locator("#noteTitle").fill("Título novo — ção");
  await ate("salvar a mudança", () => ler().tasks.some(t => t.title === "Título novo — ção"));
  await ate("agendamento", () => /[1-9]\d* lembrete\(s\) agendado/.test(log()));
  assert.ok(!/falha/.test(log()), log());
  ok("lembretes agendados no Windows");

  await a.pagina.evaluate(() => [...document.querySelectorAll("#menu button")].find(b => b.textContent === "Enviar notificação de teste").click());
  await ate("aviso de teste", () => /aviso enviado/.test(log()));
  ok("notificação de teste enviada");
  await a.pagina.waitForTimeout(1200);
  fotografar("tela.png");

  await a.pagina.keyboard.press("Escape");
  for(const [n, app] of [[2, "finance"], [3, "dots"], [1, "notes"]]){
    await a.pagina.keyboard.press("Alt+Digit" + n);
    await a.pagina.waitForFunction(x => ["finance", "dots"].every(m => document.body.classList.contains(({finance: "fin", dots: "dots"})[m] + "-mode") === (m === x)), app);
    await a.pagina.waitForTimeout(900);
    await a.pagina.screenshot({path: path.join(capturas, app + ".png")});
  }
  ok("Alt+1, 2 e 3 trocam entre Notes, Finance e Dots");

  // Segunda abertura não cria outra janela
  const segunda = spawn(exe, []);
  const codigo = await Promise.race([new Promise(r => segunda.once("exit", r)), new Promise(r => setTimeout(() => r("ainda aberta"), 10000))]);
  assert.equal(codigo, 0);
  ok("abrir de novo reaproveita a janela");

  // Fechar logo depois de uma mudança não pode perder nada
  await a.pagina.evaluate(() => window.SinapseOpenTask("teste-hoje"));
  await a.pagina.waitForFunction(() => document.getElementById("noteTitle").value === "Para hoje");
  assert.deepEqual(a.erros, []);
  await a.pagina.locator("#noteTitle").fill("Mudou antes de fechar");
  await fechar(a);
  assert.ok(ler().tasks.some(t => t.title === "Mudou antes de fechar"));
  ok("salva ao fechar");

  a = await abrir();
  await a.pagina.evaluate(() => window.SinapseCompleteTask("teste-win"));
  await ate("concluir", () => ler().tasks.find(t => t.id === "teste-win").done);
  assert.deepEqual(a.erros, []);
  await fechar(a);
  assert.ok(!/falha/.test(log()), log());
  ok("concluir pela notificação");
}catch(e){
  console.error(log());
  diagnostico("falhou no meio do teste");
  a.proc.kill();
  throw e;
}
process.exit(0);
