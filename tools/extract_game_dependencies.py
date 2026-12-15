#!/usr/bin/env python3
"""Extract the three local compile-time references from a Stardew Android ARM64 AssemblyStore.

Requires: Python 3.9+ and `pip install lz4`
The game APK and extracted DLLs remain local; do not commit or redistribute them.
"""
from __future__ import annotations

import argparse
import pathlib
import struct
import sys

try:
    import lz4.block
except ImportError:
    raise SystemExit("Missing dependency: run `python -m pip install lz4`")


TARGETS = {
    "MonoGame.Framework.dll",
    "StardewValley.dll",
    "StardewValley.GameData.dll",
}
MAX_ASSEMBLIES = 100_000
MAX_NAME_BYTES = 511
MAX_UNPACKED = 256 * 1024 * 1024


def checked_range(offset: int, size: int, limit: int, what: str) -> None:
    if offset < 0 or size < 0 or offset > limit or size > limit - offset:
        raise ValueError(f"{what} range is outside the input file")


def find_elf_payload(data: bytes) -> bytes:
    if len(data) < 64 or data[:4] != b"\x7fELF" or data[4] != 2 or data[5] != 1:
        raise ValueError("Input is not a little-endian ELF64 file")
    shoff = struct.unpack_from("<Q", data, 0x28)[0]
    shentsize, shnum, shstrndx = struct.unpack_from("<HHH", data, 0x3A)
    if shentsize < 64 or shnum == 0 or shstrndx >= shnum:
        raise ValueError("Unsupported or invalid ELF section table")
    checked_range(shoff, shentsize * shnum, len(data), "ELF section table")
    strhdr = shoff + shstrndx * shentsize
    stroff, strsize = struct.unpack_from("<QQ", data, strhdr + 0x18)
    checked_range(stroff, strsize, len(data), "ELF section-name table")
    strings = data[stroff:stroff + strsize]
    for i in range(shnum):
        off = shoff + i * shentsize
        nameoff = struct.unpack_from("<I", data, off)[0]
        if nameoff >= len(strings):
            continue
        end = strings.find(b"\0", nameoff)
        if end < 0:
            continue
        if strings[nameoff:end] == b"payload":
            payload_off, payload_size = struct.unpack_from("<QQ", data, off + 0x18)
            checked_range(payload_off, payload_size, len(data), "ELF payload")
            return data[payload_off:payload_off + payload_size]
    raise ValueError("ELF has no 'payload' section")


def parse_store(payload: bytes):
    if len(payload) < 20:
        raise ValueError("AssemblyStore header is truncated")
    magic, raw_version, local_count, global_count, index_size = struct.unpack_from("<IIIII", payload, 0)
    if magic != 0x41424158:
        raise ValueError("Invalid XABA AssemblyStore magic")
    version = raw_version & 0xFF
    if version != 2:
        raise ValueError(f"This extractor expects AssemblyStore v2, got version {version}")
    if local_count == 0 or local_count > MAX_ASSEMBLIES or global_count > MAX_ASSEMBLIES:
        raise ValueError("AssemblyStore entry count is outside supported bounds")
    if index_size != global_count * 12:
        raise ValueError("AssemblyStore index byte-size does not match global entry count")
    pos = 20
    checked_range(pos, index_size, len(payload), "global hash index")
    mappings = []
    for _ in range(global_count):
        _hash, mapping_index = struct.unpack_from("<QI", payload, pos)
        mappings.append(mapping_index)
        pos += 12
    desc_size = local_count * 28
    checked_range(pos, desc_size, len(payload), "local descriptors")
    descriptors = []
    for _ in range(local_count):
        descriptors.append(struct.unpack_from("<7I", payload, pos))
        pos += 28
    names = []
    for _ in range(local_count):
        checked_range(pos, 4, len(payload), "name length")
        name_len = struct.unpack_from("<I", payload, pos)[0]
        pos += 4
        if name_len > MAX_NAME_BYTES:
            raise ValueError(f"AssemblyStore name is too long: {name_len}")
        checked_range(pos, name_len, len(payload), "assembly name")
        name = payload[pos:pos + name_len].decode("utf-8")
        pos += name_len
        if name and not name.lower().endswith(".dll"):
            name += ".dll"
        names.append(name)
    known_indices = {desc[0] for desc in descriptors}
    if len(known_indices) != len(descriptors):
        raise ValueError("Duplicate runtime mapping index in local descriptors")
    missing = sorted(set(mappings) - known_indices)
    if missing:
        raise ValueError(f"Global index references missing runtime mappings: {missing[:8]}")
    return descriptors, names



def validate_managed_pe(data: bytes, name: str) -> None:
    if len(data) < 0x40 or data[:2] != b"MZ":
        raise ValueError(f"{name} is not a PE image")
    pe_offset = struct.unpack_from("<I", data, 0x3C)[0]
    checked_range(pe_offset, 24, len(data), f"{name} PE header")
    if data[pe_offset:pe_offset + 4] != b"PE\\0\\0":
        raise ValueError(f"{name} has no PE signature")
    _machine, section_count, _time, _symptr, _symcount, optional_size, _chars = struct.unpack_from("<HHIIIHH", data, pe_offset + 4)
    optional = pe_offset + 24
    checked_range(optional, optional_size, len(data), f"{name} optional header")
    magic = struct.unpack_from("<H", data, optional)[0]
    if magic == 0x20B:
        data_directory_offset = optional + 112
    elif magic == 0x10B:
        data_directory_offset = optional + 96
    else:
        raise ValueError(f"{name} has an unsupported PE optional-header format")
    cli_directory = data_directory_offset + 14 * 8
    checked_range(cli_directory, 8, optional + optional_size, f"{name} CLI data directory")
    cli_rva, cli_size = struct.unpack_from("<II", data, cli_directory)
    if cli_rva == 0 or cli_size < 72:
        raise ValueError(f"{name} has no valid CLR/CLI header")
    section_table = optional + optional_size
    checked_range(section_table, section_count * 40, len(data), f"{name} PE section table")
    cli_file_offset = None
    for i in range(section_count):
        section = section_table + i * 40
        virtual_size, virtual_address, raw_size, raw_pointer = struct.unpack_from("<IIII", data, section + 8)
        if virtual_address <= cli_rva < virtual_address + max(virtual_size, raw_size):
            candidate = raw_pointer + (cli_rva - virtual_address)
            checked_range(candidate, 72, len(data), f"{name} CLR/CLI header")
            cli_file_offset = candidate
            break
    if cli_file_offset is None:
        raise ValueError(f"{name} CLR/CLI header RVA is not mapped by a PE section")
    cli_header_size = struct.unpack_from("<I", data, cli_file_offset)[0]
    if cli_header_size < 72 or cli_header_size > cli_size:
        raise ValueError(f"{name} CLR/CLI header size is invalid")

def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("blob", type=pathlib.Path, help="libassemblies.arm64-v8a.blob.so")
    parser.add_argument("output", type=pathlib.Path, help="Output DependenciesDll folder")
    args = parser.parse_args()

    raw = args.blob.read_bytes()
    payload = find_elf_payload(raw)
    descriptors, names = parse_store(payload)
    wanted = {name: i for i, name in enumerate(names) if name in TARGETS}
    missing = sorted(TARGETS - set(wanted))
    if missing:
        raise ValueError("Required game references are missing: " + ", ".join(missing))

    args.output.mkdir(parents=True, exist_ok=True)
    for name in sorted(TARGETS):
        runtime_index, offset, size, _debug_off, _debug_size, _config_off, _config_size = descriptors[wanted[name]]
        checked_range(offset, size, len(payload), f"{name} compressed data")
        chunk = payload[offset:offset + size]
        if len(chunk) < 12 or chunk[:4] != b"XALZ":
            raise ValueError(f"{name} does not contain a valid XALZ header")
        unpacked_size = struct.unpack_from("<I", chunk, 8)[0]
        if unpacked_size == 0 or unpacked_size > MAX_UNPACKED:
            raise ValueError(f"{name} has an invalid decompressed size: {unpacked_size}")
        dll = lz4.block.decompress(chunk[12:], uncompressed_size=unpacked_size)
        if len(dll) != unpacked_size:
            raise ValueError(f"{name} decompressed to an unexpected length")
        validate_managed_pe(dll, name)
        destination = args.output / name
        destination.write_bytes(dll)
        print(f"OK {name}: {len(dll):,} bytes (mapping index {runtime_index})")

    print(f"Extracted {len(TARGETS)} local compile-time references to: {args.output}")
    print("Keep these proprietary game DLLs local; do not commit or redistribute them.")
    return 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except (OSError, ValueError, struct.error) as exc:
        print(f"ERROR: {exc}", file=sys.stderr)
        raise SystemExit(1)
