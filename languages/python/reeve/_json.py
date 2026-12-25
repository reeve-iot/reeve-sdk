import json


def json_of(value: object) -> bytes:
    return json.dumps(value, ensure_ascii=False, allow_nan=False).encode()
