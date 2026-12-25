import struct
from typing import NamedTuple

_ELF64_LITTLE_ENDIAN = b"\x7fELF\x02\x01"
_WITHOUT_CONTENT = 8
_LOADED = 2
_FOR_DEBUGGERS = (".debug_", ".gnu.build.attributes")
_ALSO_FOR_DEBUGGERS = {".comment", ".shstrtab", ".strtab", ".symtab"}
_ALIGNMENT = 8


class _Header(NamedTuple):
    identification: bytes
    type: int
    machine: int
    version: int
    entry: int
    segments: int
    sections: int
    flags: int
    size: int
    segment_size: int
    segment_count: int
    section_size: int
    section_count: int
    names: int


class _Segment(NamedTuple):
    type: int
    flags: int
    offset: int
    address: int
    physical_address: int
    file_size: int
    memory_size: int
    alignment: int


class _Section(NamedTuple):
    name: int
    type: int
    flags: int
    address: int
    offset: int
    size: int
    link: int
    information: int
    alignment: int
    entry_size: int


_HEADER = struct.Struct("<16sHHIQQQIHHHHHH")
_SEGMENT = struct.Struct("<IIQQQQQQ")
_SECTION = struct.Struct("<IIQQQQIIQQ")


def without_debug_information(content: bytes) -> bytes:
    """Leaves out of a compiled module what only a debugger reads. What a process loads keeps its bytes and its place.

    A file that is not one a 64-bit little endian platform loads, or that is laid out in an unusual way, is returned as
    it is.
    """
    if not content.startswith(_ELF64_LITTLE_ENDIAN) or len(content) < _HEADER.size:
        return content
    header = _Header._make(_HEADER.unpack_from(content))
    if (
        (header.segment_size, header.section_size) != (_SEGMENT.size, _SECTION.size)
        or header.sections + header.section_count * _SECTION.size != len(content)
        or not 0 < header.names < header.section_count
    ):
        return content
    segments = [
        _Segment._make(_SEGMENT.unpack_from(content, header.segments + index * _SEGMENT.size))
        for index in range(header.segment_count)
    ]
    sections = [_Section._make(fields) for fields in _SECTION.iter_unpack(content[header.sections :])]
    kept = next((index for index, each in enumerate(sections) if index > 0 and not each.flags & _LOADED), 0)
    left_out = sections[kept:]
    names = sections[header.names]
    end = max(
        (
            *(segment.offset + segment.file_size for segment in segments),
            *(section.offset + section.size for section in sections[:kept] if section.type != _WITHOUT_CONTENT),
        ),
        default=0,
    )
    if any(
        section.flags & _LOADED or section.offset < end or not _is_for_debuggers(_name(content, names, section))
        for section in left_out
    ):
        return content

    smaller = content[_HEADER.size : end] + content[names.offset : names.offset + names.size]
    smaller += bytes(-(_HEADER.size + len(smaller)) % _ALIGNMENT)
    changed = header._replace(sections=_HEADER.size + len(smaller), section_count=kept + 1, names=kept)
    table = [*sections[:kept], names._replace(offset=end)]
    return _HEADER.pack(*changed) + smaller + b"".join(_SECTION.pack(*section) for section in table)


def _name(content: bytes, names: _Section, section: _Section) -> str:
    start = names.offset + section.name
    return content[start : content.find(b"\0", start)].decode(errors="replace")


def _is_for_debuggers(name: str) -> bool:
    return name.startswith(_FOR_DEBUGGERS) or name in _ALSO_FOR_DEBUGGERS
