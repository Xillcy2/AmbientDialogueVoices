from pathlib import Path
from piper.voice import PiperVoice
import json,subprocess,wave

root=Path(__file__).resolve().parent
out=root/'pack'
out.mkdir(exist_ok=True)
phrases=json.loads((root/'phrases.json').read_text())
manifest={}
for voice in ('ljspeech','norman'):
    speech=PiperVoice.load(root/'models'/f'en_US-{voice}-medium.onnx')
    audio=out/'voices'/voice
    audio.mkdir(parents=True,exist_ok=True)
    for key,line in phrases.items():
        staging=root/'raw.wav'
        with wave.open(str(staging),'wb') as f:
            speech.synthesize_wav(line,f)
        wav=audio/(key+'.wav')
        subprocess.run(['ffmpeg','-nostdin','-v','error','-y','-i',str(staging),'-af','afade=t=in:d=0.025','-ac','1','-ar','22050','-c:a','pcm_s16le',str(wav)],check=True)
        with wave.open(str(wav),'rb') as f:
            assert (f.getnchannels(),f.getsampwidth(),f.getframerate())==(1,2,22050)
            duration=f.getnframes()/f.getframerate()
        entry=manifest.setdefault(key,{'id':key,'text':line,'clips':[]})
        entry['clips'].append({'file':wav.relative_to(out).as_posix(),'voice':voice,'seconds':round(duration,4)})
    print(voice,len(phrases),'clips',flush=True)
(out/'voices.json').write_text(json.dumps(list(manifest.values()),indent=2)+'\n')
