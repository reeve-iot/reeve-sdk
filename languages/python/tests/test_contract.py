from collections.abc import Mapping
from typing import Any

import pytest
from test_operations import CONTRACT, RECORDS

from reeve._contract import Mismatch, check

PLAIN: Mapping[str, object] = {"boolean": True, "integer": 1, "number": 0.5, "array": [], "object": {}}
TEXTS = {"uuid": "0f8fad5b-d9cb-469f-a165-70867728950e", "date-time": "2026-01-31T12:00:00+01:00"}


def sample(schema: Mapping[str, Any]) -> Any:
    match schema:
        case {"$ref": name}:
            return sample(RECORDS[name.rpartition("/")[2]])
        case {"discriminator": {"mapping": kinds}}:
            return sample({"$ref": next(iter(kinds.values()))})
        case {"const": value} | {"enum": [value, *_]}:
            return value
        case {"properties": members}:
            return {name: sample(members[name]) for name in schema.get("required", [])}
        case {"type": "string"}:
            return TEXTS.get(schema.get("format", ""), "")
        case {"type": kind}:
            return PLAIN[kind]
        case _:
            return None


@pytest.mark.parametrize("name", RECORDS)
def test_a_record_needs_its_required_members_and_takes_all_others(name: str) -> None:
    schema, reference = RECORDS[name], {"$ref": f"#/$defs/{name}"}
    record = sample(reference)
    check(reference, record)
    if "properties" in schema:
        check(reference, {member: sample(value) for member, value in schema["properties"].items()})
        for member in schema.get("required", []):
            with pytest.raises(Mismatch, match=f"'{member}' is missing"):
                check(reference, {other: value for other, value in record.items() if other != member})


@pytest.mark.parametrize("kind", ["CanonicalDevice", "TypedDiscoveredDevice"])
def test_every_kind_of_a_union_is_found_by_its_tag(kind: str) -> None:
    for variant in CONTRACT["$defs"][kind]["discriminator"]["mapping"].values():
        check({"$ref": f"#/$defs/{kind}"}, sample({"$ref": variant}))


@pytest.mark.parametrize(
    ("name", "changed", "message"),
    [
        ("LightDevice", {"isOn": "on"}, """'isOn' is "on", not true or false."""),
        ("LightDevice", {"brightness": 40.5}, "'brightness' is 40.5, not a whole number"),
        ("LightDevice", {"brightness": True}, "'brightness' is true, not a whole number"),
        ("LightDevice", {"transition": "fast"}, """'transition' is "fast", not a number."""),
        (
            "LightDevice",
            {"color": {"red": 256, "green": 0, "blue": 0}},
            "'color.red' is 256, not a whole number from 0",
        ),
        ("LightDevice", {"brigthness": 40}, "'brigthness' is not a member"),
        ("LightDevice", {"lastUpdateUtc": "2026-01-31T12:00:00"}, "not a time with its offset"),
        ("LightDevice", {"lastUpdateUtc": "2026-13-31T12:00:00Z"}, "not a time with its offset"),
        ("LightDevice", {"unmappedProperties": {}}, "'unmappedProperties' is {}, not a list."),
        ("LightDevice", {"friendlyName": None}, "'friendlyName' is null, not text."),
        ("LightDevice", {"type": "Switch"}, """'type' is "Switch", not "Light"."""),
        ("DeviceStateRequest", {"state": {"type": "Lamp"}}, """'state.type' is "Lamp", not one of Switch, Light"""),
        ("DeviceStateRequest", {"state": {}}, "'state.type' is null, not one of Switch, Light"),
        ("DeviceStateRequest", {"state": []}, r"'state' is \[\], not an object."),
        ("DeviceStateRequest", {"reportedKeys": ["a", 1]}, r"'reportedKeys\[1\]' is 1, not text."),
        ("DeviceIdRequest", {"deviceId": "7"}, """'deviceId' is "7", not a UUID."""),
        ("DataRequest", {"data": "a lamp"}, """'data' is "a lamp", not bytes in base64."""),
        ("HealthReport", {"status": "Fine"}, """'status' is "Fine", not one of"""),
        ("DeviceMetadataAllResponse", {"metadata": {"lamp": 1}}, """'metadata' is "lamp", not a UUID."""),
    ],
)
def test_a_record_that_does_not_fit_is_refused_with_the_place(
    name: str, changed: Mapping[str, object], message: str
) -> None:
    record = sample(RECORDS[name])
    with pytest.raises(Mismatch, match=message):
        check(RECORDS[name], record | changed)


@pytest.mark.parametrize("changed", [{"brightness": None}, {"transition": 1}, {"color": None}])
def test_an_optional_member_can_be_null_and_a_number_whole(changed: Mapping[str, object]) -> None:
    check(RECORDS["LightDevice"], sample(RECORDS["LightDevice"]) | changed)
