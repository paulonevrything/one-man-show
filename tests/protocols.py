"""Exercise the bridge against three local protocol doubles. Requires Python 3.11+ and websockets 16."""
import asyncio as a
import json
from pathlib import Path
import ssl
import tempfile
import urllib.request as http
import urllib.error
import websockets as ws
import contextlib

observed = []
async def vmix(reader, writer):
    xml = b'<vmix><inputs><input key="cam" number="1" title="Camera"/></inputs><active>1</active><recording>False</recording><streaming>False</streaming></vmix>\r\n'
    while line := await reader.readline():
        if line == b'XML\r\n':
            writer.write(f'XML {len(xml)}\r\n'.encode() + xml)
        elif line.startswith(b'FUNCTION'):
            observed.append(line.strip().decode())

async def easy(reader, writer):
    while line := await reader.readline():
        msg = json.loads(line)
        if msg["action"] == "connect":
            writer.write(b'{"action":"paired","requestrev":5}\r\n')
        elif msg["action"] != "heartbeat":
            assert msg["requestrev"] == "5"
            observed.append(msg["action"])

async def free(socket):
    with contextlib.suppress(ws.ConnectionClosed):
        await serve_free(socket)

async def serve_free(socket):
    await socket.send('0{}')
    assert await socket.recv() == '40'
    await socket.send('40{}')
    async for line in socket:
        msg = json.loads(json.loads(line[2:])[1])
        if msg.get('action') == 'get_actions':
            await socket.send('42["data",{"action":"get_actions","data":[{"id":"smart_toggle_stt"}]}]')
        elif msg.get('action'):
            assert msg['value'] is True
            observed.append(msg['action'])

async def main(folder):
    servers = [await a.start_server(f,'127.0.0.1',0) for f in (vmix,easy)]
    servers.append(await ws.serve(free,'127.0.0.1',0))
    config = {k:dict(host='127.0.0.1',port=s.sockets[0].getsockname()[1]) for k,s in zip(['vmix','easy','free'], servers)}
    (folder/'devices.json').write_text(json.dumps(config))
    bridge = await a.create_subprocess_exec('dotnet','Bridge/bin/Debug/net10.0/OneManShow.Bridge.dll','--data',str(folder),'--tls','true','--port','55443',stdout=a.subprocess.DEVNULL)
    try:
        for _ in range(100):
            if (folder/'pair.txt').exists(): break
            await a.sleep(.1)
        cert=ssl.create_default_context()
        cert.load_verify_locations(cadata=(folder/'OneManShow.cer').read_bytes())
        url='https://127.0.0.1:55443/api/v1/'
        client=http.build_opener(http.ProxyHandler({}),http.HTTPSHandler(context=cert))
        for _ in range(50):
            try:
                client.open(url+'health')
                raise AssertionError('Unpaired session accepted')
            except urllib.error.HTTPError as e:
                assert e.code==401
                break
            except urllib.error.URLError:
                await a.sleep(.1)
        body=json.dumps(dict(code=(folder/'pair.txt').read_text())).encode()
        r=client.open(http.Request(url+'pair',body,{'Content-Type':'application/json'}))
        cookie=r.headers['Set-Cookie'].split(';')[0]
        async with ws.connect('wss://127.0.0.1:55443/ws/v1',ssl=cert,proxy=None,additional_headers={'Cookie':cookie}) as socket:
            devices={}
            async with a.timeout(6):
                while not (all(devices.get(k,{}).get('status')=='Connected' for k in config) and 'listen' in devices['free']['controls']):
                    event=json.loads(await socket.recv())
                    if event['type']=='snapshot': devices={d['id']:d for d in event['devices']}
                    if event['type']=='delta': devices[event['device']['id']]=event['device']
            for k,action in [('vmix','record'),('easy','nextItem'),('free','listen'),('easy','nextItem')]:
                await socket.send(json.dumps(dict(type='command',id=k,device=k,action=action,value='start')))
            await a.sleep(.4)
            assert sorted(observed)==sorted(['FUNCTION StartRecording','nextSchedule','smart_toggle_stt']), observed
            print('PASS trusted TLS, pairing, WebSocket, three protocol adapters and duplicate suppression')
    finally:
        bridge.terminate()
        await bridge.wait()
        for s in servers:s.close()

with tempfile.TemporaryDirectory() as folder:
    a.run(main(Path(folder)))
