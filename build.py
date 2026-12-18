"""Regenerate both static ExitEcho pages with python build.py (Python 3.10+)."""
import json
from pathlib import Path
texts=json.loads(Path('faq.json').read_text(encoding='utf8'))
base='https://feel11ng.github.io/ExitEcho/'
repo='https://github.com/Feel11ng/ExitEcho'
latest=repo+'/releases/latest'
setup=latest+'/download/ExitEcho-Setup-x64.exe'
portable=latest+'/download/ExitEcho-x64.zip'
def ico(d,fill='none'):
 return f'<svg aria-hidden="true" viewBox="0 0 24 24" fill="{fill}" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"><path d="{d}"/></svg>'
heart=ico('M12 21 3 12C-2 5 7 0 12 6C17 0 26 5 21 12Z')
win=ico('M2 2H10V10H2Z M14 2H22V10H14Z M2 14H10V22H2Z M14 14H22V22H14Z','currentColor')
play=ico('M7 4 20 12 7 20Z','currentColor')
down=ico('M6 9 12 15 18 9')
arrow=ico('M5 19 19 5 M6 5H19V18')
next_=ico('M3 12H21M14 5l7 7-7 7')
repeat=ico('M3 12a9 9 0 1 1 2.5 6.2 M3 5v7h7')
globe=ico('M2 12a10 10 0 1 1 20 0 10 10 0 1 1-20 0M2 12h20M12 2q-9 10 0 20 9-10 0-20')
zoom=ico('M3 10V3h7M14 3h7v7M21 14v7h-7M10 21H3v-7')
save=ico('M12 3v12m-5-5 5 5 5-5M4 16v5h16v-5')
tick=ico('M4 12l5 5 11-11')
cross=ico('M5 5l14 14M19 5 5 19')
for ru in range(2):
 def l(a,b):return [a,b][ru]
 lang=l('en','ru')
 root=l('/','/ru/')
 path=root[1:]
 p=l('./','../')
 m=p+'media/'
 url=base+path
 title=l('ExitEcho — See what stays running on Windows | Feelven Studio','ExitEcho — что работает после закрытия окна Windows | Feelven Studio')
 desc=l('ExitEcho shows which processes keep running after you close a window and how much RAM they use. Try the interactive demo or download the free Windows app.','ExitEcho покажет, какие процессы остались после закрытия окна и сколько памяти они занимают. Попробуйте демо или скачайте бесплатную программу для Windows.')
 schema={'@context':'https://schema.org','@type':'SoftwareApplication','name':'ExitEcho','alternateName':'Exit Echo','publisher':{'@type':'Organization','name':'Feelven Studio','url':'https://feel11ng.github.io/'},'operatingSystem':'Windows','applicationCategory':'UtilitiesApplication','url':url,'description':desc,'inLanguage':lang,'downloadUrl':setup,'screenshot':base+'media/'+lang+'/home.png','offers':{'@type':'Offer','price':'0','priceCurrency':'USD'}}
 faq=texts[lang]['faq']
 faq.insert(1,(l('Why wait eight seconds?','Зачем ждать восемь секунд?'),l('Apps often need a few seconds to finish saving. You can set the delay from 3 to 60 seconds. Disk activity can extend it by another five seconds.','Программе может понадобиться время, чтобы сохранить файлы. Задержку можно настроить от 3 до 60 секунд. При активной работе с файлами ExitEcho может дать ещё 5 секунд.')))
 questions=''.join(f'<details><summary>{q}<i></i></summary><p>{a}</p></details>' for q,a in faq)
 labels=l(['Overview','History','Game mode','Settings','Light theme'],['Обзор','История','Игровой режим','Настройки','Светлая тема'])
 features=l(['See recent alerts, process counts and memory use at a glance.','Check which apps stayed open and what you chose to do.','Pause alerts and automatic closing while your game is visible.','Choose the delay and decide whether to check for updates.','Pick from six themes and 27 interface languages.'],['Последние срабатывания, процессы и расход памяти в одном окне.','Посмотрите, какие программы оставались в фоне и что вы с ними сделали.','Остановите уведомления и автозавершение на время игры.','Задайте задержку и выберите, проверять ли обновления.','Выберите одну из шести тем и один из 27 языков интерфейса.'])
 tabs=''.join(f'<button data-img="{name}" data-note="{note}" aria-pressed="{str(j==0).lower()}">{label}</button>' for j,(name,label,note) in enumerate(zip(['home','history','game','settings','light'],labels,features)))
 steps=l([('Install or unpack','Run the x64 installer or extract the entire ZIP and open ExitEcho.exe. Look for its icon in the system tray.'),('Close a window','After the last visible window closes, ExitEcho waits eight seconds by default. If a process stays alive, you’ll see a notification.'),('Review the processes','Check memory use and process IDs. Choose whether to keep the app running, ignore it or close its processes. Save your work first.')],[('Установите или распакуйте','Запустите установщик x64 или распакуйте весь ZIP и откройте ExitEcho.exe. Значок появится в трее рядом с часами.'),('Закройте окно','Когда закроется последнее видимое окно программы, ExitEcho по умолчанию подождёт 8 секунд. Если процесс останется, вы увидите уведомление.'),('Проверьте процессы','Посмотрите номера процессов и расход памяти. Можно оставить приложение работать, добавить его в исключения или завершить процессы. Сначала сохраните работу.')])
 guide=''.join(f'<li><h3>{a}</h3><p>{b}</p></li>' for a,b in steps)
 layers=''.join(f'<span class="pane" style="--i:{i}"><i></i></span>' for i in range(5,0,-1))
 money=l('Support','Поддержать')
 language=l('RU','EN')
 demo=l('Try closing the window','Закройте окно')
 logo='<img class="brand" src="/static/logo.svg" alt="Feelven Studio">'
 panel=l('Demo only. No access to your computer.','Это пример. У сайта нет доступа к вашим процессам.')
 html=f"""<!doctype html>
<html lang="{lang}"><head>
<meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
{texts[lang]['verification']}
<title>{title}</title><meta name="description" content="{desc}"><meta name="theme-color" content="#030405">
<link rel="canonical" href="{url}"><link rel="alternate" hreflang="en" href="{base}"><link rel="alternate" hreflang="ru" href="{base}ru/"><link rel="alternate" hreflang="x-default" href="{base}">
<meta property="og:type" content="website"><meta property="og:title" content="{title}"><meta property="og:url" content="{url}"><meta property="og:description" content="{desc}"><meta property="og:image" content="{base}media/cover-{lang}.png"><meta name="twitter:card" content="summary_large_image">
<link rel="icon" href="{m}logo-32.png"><link rel="stylesheet" href="{p}echo.css?v=4">
<script defer src="{p}echo.js?v=5"></script><script type="application/ld+json">{json.dumps(schema,ensure_ascii=False)}</script>
<script defer src="/static/metrics.js?v=1"></script></head><body id="top">
<header><nav class="wrap"><a class="word" href="{root}">{logo}</a>
<div class="links"><a href="#tour">{l('Interface','Интерфейс')}</a><a href="#start">{l('Quick start','Как начать')}</a><a href="#faq">FAQ</a><a href="{repo}">GitHub {arrow}</a></div>
<a class="language" href="{l('./ru/','../')}" hreflang="{l('ru','en')}">{globe}{language}</a>
<a class="support" href="{root}support/">{heart} {money}</a></nav></header>
<main>
<div class="journey" data-phase="open">
 <div class="stage">
  <div class="field" aria-hidden="true"><img src="{m}echo.webp" fetchpriority="high" alt=""><canvas></canvas></div>
  <div class="wrap set">
   <div class="intro">
    <a class="version" href="#news"><em></em><span>v1.0.3</span><i></i>{l('What’s new','Что нового')}{down}</a>
    <h1>ExitEcho</h1>
    <p>{l('See which processes keep running after you close a window and how much RAM they use.','Узнайте, какие процессы остаются после закрытия окна и сколько памяти они занимают.')}</p>
    <div class="actions">
     <div class="split"><a href="{setup}">{win}{l('Download for Windows','Скачать для Windows')}</a><button aria-expanded="false" aria-controls="menu" aria-label="{l('Other downloads','Другие версии')}">{down}</button>
      <div id="menu" hidden><a href="{portable}">{l('Portable','Без установки')} · ZIP x64 {save}</a><a href="{latest}">{l('Experimental','Экспериментальная')} · x86 {arrow}</a><a href="{latest}">SHA-256 · GitHub {arrow}</a></div>
     </div>
     <a id="watch" href="{m}{lang}.mp4?v=2">{play}{l('Watch demo','Демо')} <small>0:24</small></a>
    </div>
    <div class="facts">{l('Free','Бесплатно')}<i></i> Windows x64 <i></i><a id="downloads" href="{repo}/releases">MIT</a></div>
   </div>
   <div class="object">
    <button class="closeApp" aria-label="{demo}" aria-describedby="hint">
     <span class="glass">{layers}<span class="pane front" style="--i:0"><i></i><span class="bevel"></span><img src="{m}chrome.webp" alt=""><span class="specular"></span></span></span>
    </button>
    <button id="hint"><span>{demo}</span><svg aria-hidden="true" viewBox="0 0 60 41"><path d="M1 39C28 37 42 23 48 3M35 10 48 2l6 13"/></svg></button>
   </div>
   <div class="explain" inert>
    <span class="kicker"><em></em>{l('Interactive demo','Интерактивное демо')}</span>
    <h2>{l('Window closed.<br>Still running.','Окно закрыто.<br>А процесс?')}</h2>
    <p>{l('ExitEcho waits eight seconds by default, then tells you what stayed behind. You choose what to do next.','По умолчанию ExitEcho ждёт 8 секунд и показывает, что осталось в памяти. Дальше решаете вы.')}</p>
    <button class="reset">{repeat}{l('Replay','Повторить')}</button>
   </div>
   <div class="result" inert>
    <div class="inspector">
     <div class="cap"><img src="{m}logo-32.png" alt="">ExitEcho <span>{l('Example','Пример')}</span></div>
     <div class="summary"><h3>DemoApp</h3><strong>≈89 {l('MB','МБ')}</strong></div>
     <div class="rows"><div><b>DemoApp</b><span>PID 12488</span><strong>{l('67.1 MB','67,1 МБ')}</strong></div><div><b>Renderer</b><span>PID 14208</span><strong>{l('21.0 MB','21,0 МБ')}</strong></div></div>
     <div class="choice"><button id="ignore">{l('Ignore','Игнорировать')}</button><button id="stop">{l('End processes','Завершить процессы')}</button></div>
     <div class="outcome" hidden><p role="status"></p><button id="again">{repeat}{l('Try again','Ещё раз')}</button></div>
    </div>
    <small>{panel}</small>
   </div>
   <canvas id="trail" hidden aria-hidden="true"></canvas>
  </div>
  <div class="wrap bottom">
    <button class="scroll"><span>{down}</span>{l('Scroll to try','Листайте вниз')}</button>
    <a class="skip" href="#tour">{l('See the app','К интерфейсу')}{down}</a>
    <button id="motion" aria-pressed="true" aria-label="{l('Motion','Анимация')}"><i></i><i></i><i></i><i></i><i></i><span>{l('Motion','Анимация')}</span></button>
  </div>
 </div>
</div>
<section id="tour" class="wrap">
 <div class="headline"><div><span class="kicker"><em></em>{l('Inside ExitEcho','Интерфейс')}</span><h2>{l('Take a closer look.','Внутри ExitEcho.')}</h2></div>
 <p aria-live="polite" id="caption">{features[0]}</p></div>
 <div class="tabs">{tabs}</div>
 <div class="gallery">
  <div class="housing"><button class="screen" aria-label="{l('Enlarge screenshot','Увеличить снимок')}"><img id="shot" width="2120" height="1440" loading="lazy" src="{m}{lang}/home.png" alt="ExitEcho · {labels[0]}"><span>{zoom}</span></button></div>
  <button class="prev" aria-label="{l('Previous','Назад')}">{next_}</button><button class="next" aria-label="{l('Next','Вперёд')}">{next_}</button>
 </div>
 <div class="footnote"><span id="position">01 / 05</span><a class="movie" href="{m}{lang}.mp4?v=2">{play} {l('See ExitEcho in motion','Посмотреть в действии')} · 0:24</a></div>
</section>
<section id="game">
 <div class="sky" aria-hidden="true"><div class="planet"></div><img class="ridge" src="{m}mountain.webp" loading="lazy" alt=""><div class="sweep"></div></div>
 <div class="wrap game-grid"><div class="gamecopy">
  <span class="kicker"><em></em>{l('Game mode','Игровой режим')}</span>
  <h2>{l('Stay in<br>the game.','Только вы<br>и игра.')}</h2>
  <p>{l('While your game is visible, ExitEcho can pause alerts and automatic closing. Events stay in History.','Пока игра на экране, ExitEcho может приостановить уведомления и автозавершение. События сохранятся в истории.')}</p>
  <button id="gaming" role="switch" aria-checked="false"><span></span>{l('Game mode','Игровой режим')}</button>
 </div>
 <div class="simulation"><div class="alert"><div class="cap"><img src="{m}logo-32.png" alt="">ExitEcho</div><b>DemoApp</b><span>{l('2 processes still running · 89 MB','Осталось 2 процесса · 89 МБ')}</span></div>
 <div class="quiet" aria-hidden="true">{tick}{l('Saved to History','Сохранено в истории')}</div></div>
 </div><div class="wrap gamestatus"><span>{l('Simulation','Симуляция')}</span><span role="status">{l('Alerts on','Уведомления включены')}</span></div>
</section>
<section id="start"><div class="wrap">
 <span class="kicker"><em></em>{l('Quick start','Быстрый старт')}</span>
 <h2>{l('Ready in three steps.','Три шага до запуска.')}</h2>
 <div class="start-grid"><ol>{guide}</ol><div class="setup"><img loading="lazy" width="612" height="471" src="{m}installer.png" alt="{l('ExitEcho installer in Russian','Установщик ExitEcho')}"></div></div>
 <div class="files"><a href="{setup}">{win}{l('Windows installer','Установщик Windows')} <small>EXE · x64</small>{save}</a><a href="{portable}">{l('Portable','Без установки')} <small>ZIP · x64</small> {save}</a><a href="{latest}">{l('Other builds','Другие сборки')} <small>x86 · SHA-256</small>{arrow}</a></div>
 <p class="warning">{l('Unsigned installer. Windows may show a SmartScreen warning. Check the SHA-256 hash on GitHub before running.','У установщика нет цифровой подписи. Windows может показать предупреждение SmartScreen. Перед запуском сверьте SHA-256 с данными на GitHub.')}</p>
</div></section>
<section id="news" class="wrap splitrow"><div><span class="kicker"><em></em>{l('Release notes','Что нового')}</span><h2>ExitEcho 1.0.3</h2><a href="{repo}/releases">{l('All releases','Все версии')} {arrow}</a></div>
<div><p>{l('The new installer shows live progress and installs in one click. The classic wizard is still available.','Новый установщик показывает ход распаковки и устанавливает ExitEcho в один клик. Пошаговый режим тоже доступен.')}</p><p>{l('1.0.2 fixed the version number in Windows and added automatic retries after update timeouts. 1.0.1 added a support button in the sidebar.','В 1.0.2 исправили номер версии в списке программ Windows и добавили повторные попытки при тайм-ауте обновления. В 1.0.1 в боковом меню появилась кнопка поддержки.')}</p></div></section>
<section id="faq" class="wrap splitrow"><div><h2>{l('Questions','Вопросы')}</h2><a href="{repo}/issues">{l('Report an issue','Сообщить о проблеме')} {arrow}</a></div><div>{questions}</div></section>
<section id="support"><div class="wrap"><h2>{l('Support development','Поддержать разработку')}</h2>
<p>{l('ExitEcho is free and open source. If you like it, you can help fund development.','ExitEcho бесплатна, исходный код открыт. Если программа пригодилась, можно поддержать разработку.')}</p>
<a class="support" href="{root}support/">{heart} {money}</a><a href="{root}apps/">{l('All apps','Все программы')}{next_}</a></div></section>
</main><footer class="wrap"><a href="{root}">{logo}</a><span>Small footprint. Big impact.</span><a href="{repo}/blob/main/LICENSE">MIT</a><a href="{repo}">GitHub {arrow}</a></footer>
<dialog aria-label="ExitEcho"><button class="dismiss" aria-label="{l('Close','Закрыть')}">{cross}</button><video width="1920" height="1080" controls playsinline hidden preload="none"></video><img id="large" loading="lazy" src="{m}{lang}/home.png" hidden alt="ExitEcho">
<div id="confirm" hidden><h3>{l('End both processes?','Завершить оба процесса?')}</h3><p>{l('This example only affects the demo. In the app, save your work before ending a process.','Это действие затронет только пример. В самой программе перед завершением процесса сохраните работу.')}</p><div class="choice"><button id="cancel">{l('Cancel','Отмена')}</button><button id="end">{l('End both','Завершить')}</button></div></div>
</dialog></body></html>"""
 Path(path+'index.html').write_text(html,encoding='utf8')
