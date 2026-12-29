"""Nainstaluje Windows 10 do virtuálního počítače, spustí v něm jednu část zkoušky a sebere výsledky.

pocitac.py <instalační ISO Windows> <složka s náplní zkoušky> <část> <složka pro výsledky>
Potřebuje Linux s KVM, qemu-system-x86_64, qemu-img a genisoimage.
"""
import http.server
import json
import os
import shutil
import socket
import subprocess
import sys
import tempfile
import threading
import time
import urllib.parse
import xml.etree.ElementTree as ET

HERE = os.path.dirname(os.path.abspath(__file__))
LIMIT = 80 * 60
# Bez úplné sady doplňků pro Windows se virtuální počítač na strojích GitHubu občas zastavil,
# i při instalaci Windows: všechny procesory jely naplno a disk stál.
CPU = ('host,hv_relaxed,hv_vapic,hv_spinlocks=0x1fff,hv_time,hv_vpindex,hv_runtime,hv_synic,hv_stimer,'
       'hv_tlbflush,hv_ipi,hv_frequencies,hv_reset')
KEYS = {':': ['shift', 'semicolon'], '\\': ['backslash'], '.': ['dot'], ' ': ['spc'], '-': ['minus']}


def log(text):
    print(time.strftime('%H:%M:%S ') + text, flush=True)


class Monitor:
    """Ovládání virtuálního počítače zvenku: snímek obrazovky, klávesnice, myš."""

    def __init__(self, path):
        self.lock = threading.Lock()
        self.socket = socket.socket(socket.AF_UNIX)
        for _ in range(100):
            try:
                self.socket.connect(path)
                break
            except OSError:
                time.sleep(0.1)
        self.lines = self.socket.makefile('r')
        self.lines.readline()
        self('qmp_capabilities')

    def __call__(self, command, **arguments):
        with self.lock:
            self.socket.sendall(json.dumps({'execute': command, 'arguments': arguments}).encode() + b'\n')
            while True:
                answer = json.loads(self.lines.readline())
                if 'error' in answer:
                    raise RuntimeError(command + ': ' + answer['error']['desc'])
                if 'return' in answer:
                    return answer['return']

    def keys(self, names):
        self('send-key', keys=[{'type': 'qcode', 'data': n} for n in names])
        time.sleep(0.15)

    def click(self, x, y, width, height):
        def send(*events):
            self('input-send-event', events=list(events))
            time.sleep(0.15)
        send({'type': 'abs', 'data': {'axis': 'x', 'value': x * 32767 // width}},
             {'type': 'abs', 'data': {'axis': 'y', 'value': y * 32767 // height}})
        for down in (True, False):
            send({'type': 'btn', 'data': {'button': 'left', 'down': down}})


def main(iso, load, part, results):
    os.makedirs(results, exist_ok=True)
    work = tempfile.mkdtemp(dir=os.environ.get('RUNNER_TEMP'))
    disk, extra, control = (os.path.join(work, n) for n in ('disk.qcow2', 'zkouska.iso', 'qmp'))

    with open(os.path.join(load, 'cast.txt'), 'w') as f:
        f.write(part)
    shutil.copy(os.path.join(HERE, 'zkouska.ps1'), load)
    root = os.path.join(work, 'iso')
    os.mkdir(root)
    shutil.make_archive(os.path.join(root, 'zkouska'), 'zip', load)
    for name in ('Autounattend.xml', 'zacni.ps1'):
        shutil.copy(os.path.join(HERE, name), root)
    subprocess.run(['genisoimage', '-quiet', '-J', '-r', '-V', 'ZKOUSKA', '-o', extra, root], check=True)
    subprocess.run(['qemu-img', 'create', '-q', '-f', 'qcow2', disk, '50G'], check=True)

    memory = os.sysconf('SC_PAGE_SIZE') * os.sysconf('SC_PHYS_PAGES') >> 30
    machine = subprocess.Popen([
        'qemu-system-x86_64', '-machine', 'q35,accel=kvm', '-smp', str(os.cpu_count()), '-m', '%dG' % (8 if memory > 12 else 4),
        '-cpu', CPU, '-rtc', 'base=utc', '-display', 'none', '-vga', 'std',
        '-qmp', 'unix:%s,server=on,wait=off' % control, '-device', 'qemu-xhci', '-device', 'usb-tablet',
        '-netdev', 'user,id=net', '-device', 'e1000e,netdev=net',
        # Disk se hlásí jako klasický s otáčkami, takže se vyzkouší i skutečná defragmentace.
        '-drive', 'if=none,id=hd,format=qcow2,cache=unsafe,discard=unmap,file=' + disk,
        '-device', 'ide-hd,drive=hd,bus=ide.0,rotation_rate=7200,bootindex=1',
        '-drive', 'if=none,id=win,media=cdrom,readonly=on,file=' + iso, '-device', 'ide-cd,drive=win,bus=ide.1,bootindex=2',
        '-drive', 'if=none,id=extra,media=cdrom,readonly=on,file=' + extra, '-device', 'ide-cd,drive=extra,bus=ide.2'])
    monitor = Monitor(control)
    done = threading.Event()
    end = {}

    def photo(name):
        monitor('screendump', filename=os.path.join(results, name + '.png'), format='png')

    class Requests(http.server.BaseHTTPRequestHandler):
        def answer(self, act):
            try:
                act()
                code = 200
            except Exception as error:  # chyba patří zkoušce, ne serveru
                log('Požadavek %s: %r' % (self.path, error))
                code = 500
            self.send_response(code)
            self.send_header('Content-Length', '0')
            self.end_headers()

        def do_GET(self):
            what, *rest = [urllib.parse.unquote(p) for p in self.path.strip('/').split('/')]

            def act():
                if what == 'snimek':
                    photo(os.path.basename(rest[0]))
                elif what == 'klavesy':
                    monitor.keys(rest[0].split('-'))
                elif what == 'text':
                    for letter in rest[0]:
                        monitor.keys(KEYS.get(letter, [letter]))
                elif what == 'klik':
                    monitor.click(*map(int, rest))
                else:
                    raise ValueError('neznámý požadavek')
            self.answer(act)

        def do_PUT(self):
            what, *rest = [urllib.parse.unquote(p) for p in self.path.strip('/').split('/')]
            body = self.rfile.read(int(self.headers.get('Content-Length', 0)))

            def act():
                if what == 'soubor':
                    with open(os.path.join(results, os.path.basename(rest[0])), 'wb') as f:
                        f.write(body)
                elif what == 'zprava':
                    log('Z počítače: ' + body.decode('utf-8', 'replace'))
                elif what == 'konec':
                    end.update(state=rest[0], text=body.decode('utf-8', 'replace'))
                    done.set()
                else:
                    raise ValueError('neznámý požadavek')
            self.answer(act)

        def log_message(self, *_):
            pass

    server = http.server.ThreadingHTTPServer(('127.0.0.1', 8123), Requests)
    threading.Thread(target=server.serve_forever, daemon=True).start()

    def processor_time():
        with open('/proc/%d/stat' % machine.pid) as f:
            fields = f.read().rsplit(')', 1)[1].split()
        return (int(fields[11]) + int(fields[12])) / os.sysconf('SC_CLK_TCK')

    started, busy, size, stopped = time.time(), 0, 0, 0
    while not done.wait(60) and machine.poll() is None and time.time() - started < LIMIT:
        minute = int(time.time() - started) // 60
        before, busy = busy, processor_time()
        old_size, size = size, os.stat(disk).st_blocks
        log('%d min, disk %.2f GB, procesor %d s za minutu, stav %s' % (
            minute, size / 2 ** 21, busy - before, monitor('query-status')['status']))
        photo('prubezne-%02d' % minute)
        stopped = stopped + 1 if size == old_size and busy - before > 55 * os.cpu_count() else 0
        if stopped == 4:
            end.update(state='chyba', text='Virtuální počítač se zastavil, procesory jedou naplno a disk stojí.')
            break
    if machine.poll() is None:
        photo('zz-konec')
        machine.kill()
    server.shutdown()
    shutil.rmtree(work, ignore_errors=True)
    return report(end or {'state': 'chyba', 'text': 'Zkouška nedoběhla do konce.'}, part, results)


def note(kind, title, text):
    print('::%s title=%s::%s' % (kind, title, text.replace('%', '%25').replace('\r', '').replace('\n', '%0A')), flush=True)


def report(end, part, results):
    failed = end['state'] != 'ok'
    if failed:
        note('error', 'Zkouška', end['text'])
    for name in sorted(os.listdir(results)):
        if name.endswith('.txt'):
            with open(os.path.join(results, name), encoding='utf-8-sig') as f:
                note('notice', name[:-4], f.read())
    tests = os.path.join(results, 'testy.xml')
    if part != 'aplikace':
        if not os.path.exists(tests):
            note('error', 'Testy', 'Testy nezapsaly výsledek.')
            return 1
        all_tests = ET.parse(tests).getroot().findall('.//test')
        bad = [t for t in all_tests if t.get('result') == 'Fail']
        skipped = [t.get('name') for t in all_tests if t.get('result') == 'Skip']
        note('notice', 'Testy', 'celkem %d, neúspěšné %d, přeskočené %d %s' % (len(all_tests), len(bad), len(skipped), ', '.join(skipped)))
        for t in bad:
            note('error', t.get('name'), '%s\n%s' % (t.findtext('.//message'), t.findtext('.//stack-trace')))
        failed = failed or bool(bad) or bool(skipped) or not all_tests
    return 1 if failed else 0


if __name__ == '__main__':
    sys.exit(main(*sys.argv[1:]))
