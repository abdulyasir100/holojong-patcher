"""Demux the video stream (@SFV, channel 0) of an unencrypted CRI USM into a file ffmpeg can read. Read-only on the input.
  python -I tools/usm_demux.py IN.usm OUT.ivf
USM chunk: sig[4] size:u32be | unk:u8 payload_off:u8 padding:u16be ch:u8 _:u8 _:u8 type:u8 ... ; payload = [8+payload_off, 8+size-padding)"""
import struct, sys
data = open(sys.argv[1], "rb").read(); out = open(sys.argv[2], "wb")
i = n = 0
while i + 8 <= len(data):
    sig, size = data[i:i + 4], struct.unpack(">I", data[i + 4:i + 8])[0]
    if sig == b"@SFV":
        off, pad = data[i + 9], struct.unpack(">H", data[i + 10:i + 12])[0]
        ch, typ = data[i + 12], data[i + 15]
        if ch == 0 and typ == 0:
            out.write(data[i + 8 + off:i + 8 + size - pad]); n += 1
    i += 8 + size
out.close(); print(n, "video chunks")
assert open(sys.argv[2], "rb").read(4) == b"DKIF", "not an IVF stream (encrypted or a different codec)"
