#ifndef TSMP_ANDC_INCLUDED
#define TSMP_ANDC_INCLUDED
#include "Packages/com.kibalab.tsmp.core/Shaders/TSMP.cginc"

uint TSMPANDCWord(uint2 origin, uint word)
{
    TSMPByteView v;
    v.channel = origin.x >> 16;
    v.length = origin.x & 65535u;
    v.offset = origin.y;
    v.valueType = TSMP_TYPE_BYTES;
    uint offset = word * 4u;
    if (offset >= v.length) return 0u;
    return TSMPReadBytesLE(v, offset, min(4u, v.length - offset));
}

#define ANDC_WORD(o, w) TSMPANDCWord(o, w)
#include "Packages/com.kibalab.andc/Shaders/ANDCData.cginc"
#undef ANDC_WORD

bool TSMPTryGetANDCField(uint channel, uint id, uint hash, uint expectedType, out ANDCFieldView field)
{
    field = (ANDCFieldView)0;
    uint type, format;
    TSMPByteView body;
    if (!TSMPTryGetCompressedField(channel, id, hash, type, format, body) ||
        type != expectedType || format != 0x43444e41u) return false;
    ANDCView frame;
    if (!ANDCTryOpen(uint2((channel << 16) | body.length, body.offset), body.length, frame) ||
        frame.count != 1u || !ANDCCheckCrc(frame)) return false;
    ANDCFieldView decoded;
    if (!ANDCTryField(frame, 0u, decoded) || decoded.type != type) return false;
    field = decoded;
    return true;
}

bool TSMPANDCTryOpen(TSMPByteView v, out ANDCView frame)
{
    frame = (ANDCView)0;
    if (v.valueType != TSMP_TYPE_BYTES || v.length <= 6u || v.length > 65535u ||
        TSMPReadUInt16LE(v, 0u) != 0x0180u || TSMPReadUInt32LE(v, 2u) != 0x43444e41u) return false;
    uint size = v.length - 6u;
    return ANDCTryOpen(uint2((v.channel << 16) | size, v.offset + 6u), size, frame);
}

bool TSMPTryGetANDC(uint channel, uint id, uint hash, out ANDCView frame)
{
    TSMPByteView v;
    frame = (ANDCView)0;
    if (!TSMPTryGetBytes(channel, id, hash, v) || !TSMPANDCTryOpen(v, frame)) return false;
    return ANDCCheckCrc(frame);
}
#endif
