import argparse
import math
import re
from dataclasses import dataclass
from pathlib import Path
from typing import Dict, Iterable, List, Optional, Sequence, Tuple
import xml.etree.ElementTree as ET

from PyPDF2 import PdfReader


@dataclass
class ParsedEvent:
    onset_quarter: float
    duration_quarter: float
    midi: int


NOTE_PATTERN = re.compile(
    r"^(?P<step>[A-Ga-g])(?P<acc>#|b)?(?P<oct>-?\d)(?:[:/](?P<dur>[whqest]|\d+(?:/\d+)?|\d*\.\d+))?$"
)
REST_PATTERN = re.compile(
    r"^(?:R|REST|rest)(?:[:/](?P<dur>[whqest]|\d+(?:/\d+)?|\d*\.\d+))?$"
)
TEMPO_PATTERN = re.compile(r"(?:tempo|bpm)\s*[:=]?\s*(\d{2,3})", re.IGNORECASE)
TAB_LINE_PATTERN = re.compile(r"^\s*([eBGDAE])\s*\|([\-0-9|\s]+)$")
UNLABELED_TAB_LINE_PATTERN = re.compile(r"^[\-0-9hpbr/~^|\s]{6,}$")

# Standard guitar TAB string order top-to-bottom (high e first)
DEFAULT_STRING_ORDER: List[str] = ["e", "B", "G", "D", "A", "E"]

STRING_TUNING_MIDI: Dict[str, int] = {
    "E": 40,  # low E2
    "A": 45,
    "D": 50,
    "G": 55,
    "B": 59,
    "e": 64,  # high E4
}


def extract_pdf_text(pdf_path: Path) -> str:
    reader = PdfReader(str(pdf_path))
    parts: List[str] = []
    for page in reader.pages:
        text = page.extract_text() or ""
        parts.append(text)
    return "\n".join(parts)


def detect_tempo(text: str, default_tempo: int) -> int:
    m = TEMPO_PATTERN.search(text)
    if not m:
        return default_tempo
    value = int(m.group(1))
    return max(30, min(260, value))


def parse_duration_token(token: Optional[str], default_quarter: float) -> float:
    if not token:
        return default_quarter

    symbol_map = {
        "w": 4.0,
        "h": 2.0,
        "q": 1.0,
        "e": 0.5,
        "s": 0.25,
        "t": 0.125,
    }

    t = token.strip().lower()
    if t in symbol_map:
        return symbol_map[t]

    if "/" in t:
        num_s, den_s = t.split("/", 1)
        try:
            num = float(num_s)
            den = float(den_s)
            if den <= 0:
                return default_quarter
            return max(0.0625, 4.0 * (num / den))
        except ValueError:
            return default_quarter

    try:
        value = float(t)
        if value >= 1:
            # 4 -> quarter, 8 -> eighth, 16 -> sixteenth
            return max(0.0625, 4.0 / value)
        return max(0.0625, value)
    except ValueError:
        return default_quarter


def pitch_to_midi(step: str, accidental: Optional[str], octave: int) -> int:
    semitones = {"C": 0, "D": 2, "E": 4, "F": 5, "G": 7, "A": 9, "B": 11}
    base = semitones[step.upper()]
    if accidental == "#":
        base += 1
    elif accidental == "b":
        base -= 1
    return (octave + 1) * 12 + base


def parse_events_from_note_tokens(text: str, default_duration_quarter: float) -> List[ParsedEvent]:
    events: List[ParsedEvent] = []
    onset = 0.0
    tokens = re.split(r"\s+", text)

    for token in tokens:
        if not token:
            continue

        rest_match = REST_PATTERN.match(token)
        if rest_match:
            dur = parse_duration_token(rest_match.group("dur"), default_duration_quarter)
            onset += dur
            continue

        note_match = NOTE_PATTERN.match(token)
        if not note_match:
            continue

        step = note_match.group("step")
        acc = note_match.group("acc")
        octv = int(note_match.group("oct"))
        dur = parse_duration_token(note_match.group("dur"), default_duration_quarter)

        events.append(ParsedEvent(onset_quarter=onset, duration_quarter=dur, midi=pitch_to_midi(step, acc, octv)))
        onset += dur

    return events


def _is_unlabeled_tab_line(line: str) -> bool:
    s = line.strip()
    if len(s) < 6:
        return False
    if not UNLABELED_TAB_LINE_PATTERN.match(s):
        return False
    # Must contain at least one digit (a fret) or a dash sequence (indicates real TAB)
    return bool(re.search(r"[0-9]", s) or s.count("-") >= 4)


def _collect_tab_blocks(lines: Sequence[str]) -> List[List[Tuple[str, str]]]:
    blocks: List[List[Tuple[str, str]]] = []
    current: List[Tuple[str, str]] = []
    seen_strings: set = set()
    # Unlabeled-block accumulator
    unlabeled_run: List[str] = []

    def _flush_unlabeled() -> None:
        """Group accumulated unlabeled lines into blocks of 6 using default string order."""
        n = len(DEFAULT_STRING_ORDER)
        for start in range(0, len(unlabeled_run) - (n - 1), n):
            chunk = unlabeled_run[start:start + n]
            block: List[Tuple[str, str]] = []
            for string_name, body in zip(DEFAULT_STRING_ORDER, chunk):
                block.append((string_name, body.replace(" ", "")))
            if len(block) >= 4:
                blocks.append(block)
        unlabeled_run.clear()

    for line in lines:
        m = TAB_LINE_PATTERN.match(line)
        if m:
            # Flush any pending unlabeled run before starting/continuing labeled block
            if unlabeled_run:
                _flush_unlabeled()
            string_name = m.group(1)
            tab_body = m.group(2).replace(" ", "")
            if string_name in seen_strings and len(current) >= 4:
                blocks.append(current)
                current = []
                seen_strings = set()
            current.append((string_name, tab_body))
            seen_strings.add(string_name)
            continue

        # Not a labeled TAB line: flush labeled block if any
        if current:
            if len(current) >= 4:
                blocks.append(current)
            current = []
            seen_strings = set()

        if _is_unlabeled_tab_line(line):
            unlabeled_run.append(line)
        else:
            if unlabeled_run:
                _flush_unlabeled()

    # End of input
    if current and len(current) >= 4:
        blocks.append(current)
    if unlabeled_run:
        _flush_unlabeled()

    return blocks


def parse_events_from_tab(text: str, column_step_quarter: float, note_duration_quarter: Optional[float]) -> List[ParsedEvent]:
    lines = text.splitlines()
    blocks = _collect_tab_blocks(lines)
    events: List[ParsedEvent] = []
    onset_offset = 0.0
    step = max(0.03125, column_step_quarter)
    fixed_duration = max(step, note_duration_quarter) if note_duration_quarter is not None else step

    for block in blocks:
        normalized = [(name, body.replace("|", "-")) for name, body in block if name in STRING_TUNING_MIDI]
        if not normalized:
            continue

        max_len = max(len(body) for _, body in normalized)
        by_string: Dict[str, str] = {}
        for name, body in normalized:
            by_string[name] = body.ljust(max_len, "-")

        for col in range(max_len):
            column_midis: List[int] = []
            for string_name, body in by_string.items():
                ch = body[col]
                if not ch.isdigit():
                    continue

                if col > 0 and body[col - 1].isdigit():
                    continue

                end = col + 1
                while end < len(body) and body[end].isdigit():
                    end += 1

                fret_text = body[col:end]
                fret = int(fret_text)
                midi = STRING_TUNING_MIDI[string_name] + fret
                column_midis.append(midi)

            if not column_midis:
                continue

            onset = onset_offset + (col * step)
            for midi in column_midis:
                events.append(
                    ParsedEvent(onset_quarter=onset, duration_quarter=fixed_duration, midi=midi)
                )

        onset_offset += max_len * step

    return events


def midi_to_pitch(midi: int) -> Tuple[str, int, int]:
    names = [
        ("C", 0),
        ("C", 1),
        ("D", 0),
        ("D", 1),
        ("E", 0),
        ("F", 0),
        ("F", 1),
        ("G", 0),
        ("G", 1),
        ("A", 0),
        ("A", 1),
        ("B", 0),
    ]
    pitch_class = midi % 12
    octave = (midi // 12) - 1
    step, alter = names[pitch_class]
    return step, alter, octave


def _add_note(
    measure: ET.Element,
    midi: int,
    duration_units: int,
    as_chord: bool,
) -> None:
    note = ET.SubElement(measure, "note")
    if as_chord:
        ET.SubElement(note, "chord")

    pitch = ET.SubElement(note, "pitch")
    step, alter, octave = midi_to_pitch(midi)
    ET.SubElement(pitch, "step").text = step
    if alter != 0:
        ET.SubElement(pitch, "alter").text = str(alter)
    ET.SubElement(pitch, "octave").text = str(octave)

    ET.SubElement(note, "duration").text = str(duration_units)
    ET.SubElement(note, "voice").text = "1"
    ET.SubElement(note, "type").text = "quarter"


def _add_rest(measure: ET.Element, duration_units: int) -> None:
    note = ET.SubElement(measure, "note")
    ET.SubElement(note, "rest")
    ET.SubElement(note, "duration").text = str(duration_units)
    ET.SubElement(note, "voice").text = "1"
    ET.SubElement(note, "type").text = "quarter"


def _ensure_measure(part: ET.Element, measure_no: int) -> ET.Element:
    measure = ET.SubElement(part, "measure", number=str(measure_no))
    return measure


def events_to_musicxml(
    events: Sequence[ParsedEvent],
    out_path: Path,
    title: str,
    tempo_bpm: int,
    divisions: int,
    beats: int = 4,
    beat_type: int = 4,
) -> None:
    if not events:
        raise ValueError("No note events were parsed from the PDF text.")

    div = max(1, divisions)
    events_sorted = sorted(events, key=lambda e: (e.onset_quarter, e.midi))

    root = ET.Element("score-partwise", version="3.1")
    work = ET.SubElement(root, "work")
    ET.SubElement(work, "work-title").text = title

    part_list = ET.SubElement(root, "part-list")
    score_part = ET.SubElement(part_list, "score-part", id="P1")
    ET.SubElement(score_part, "part-name").text = "Guitar"

    part = ET.SubElement(root, "part", id="P1")

    measure_no = 1
    measure = _ensure_measure(part, measure_no)
    attributes = ET.SubElement(measure, "attributes")
    ET.SubElement(attributes, "divisions").text = str(div)
    time = ET.SubElement(attributes, "time")
    ET.SubElement(time, "beats").text = str(beats)
    ET.SubElement(time, "beat-type").text = str(beat_type)
    clef = ET.SubElement(attributes, "clef")
    ET.SubElement(clef, "sign").text = "G"
    ET.SubElement(clef, "line").text = "2"

    direction = ET.SubElement(measure, "direction", placement="above")
    direction_type = ET.SubElement(direction, "direction-type")
    metronome = ET.SubElement(direction_type, "metronome")
    ET.SubElement(metronome, "beat-unit").text = "quarter"
    ET.SubElement(metronome, "per-minute").text = str(tempo_bpm)

    beats_per_measure_quarter = beats * (4.0 / beat_type)
    current_time = 0.0
    event_index = 0

    while event_index < len(events_sorted):
        group_onset = events_sorted[event_index].onset_quarter
        group_end = group_onset
        group: List[ParsedEvent] = []

        while event_index < len(events_sorted) and math.isclose(
            events_sorted[event_index].onset_quarter, group_onset, abs_tol=1e-6
        ):
            ev = events_sorted[event_index]
            group.append(ev)
            group_end = max(group_end, ev.onset_quarter + ev.duration_quarter)
            event_index += 1

        while current_time < group_onset - 1e-9:
            measure_pos = current_time % beats_per_measure_quarter
            remain_in_measure = beats_per_measure_quarter - measure_pos
            rest_quarter = min(group_onset - current_time, remain_in_measure)
            rest_units = max(1, int(round(rest_quarter * div)))
            _add_rest(measure, rest_units)
            current_time += rest_quarter

            if math.isclose(current_time % beats_per_measure_quarter, 0.0, abs_tol=1e-6):
                measure_no += 1
                measure = _ensure_measure(part, measure_no)

        duration_quarter = max(0.0625, group_end - group_onset)
        duration_units = max(1, int(round(duration_quarter * div)))

        group_sorted = sorted(group, key=lambda e: e.midi)
        for idx, ev in enumerate(group_sorted):
            _add_note(measure, ev.midi, duration_units, as_chord=(idx > 0))

        current_time = max(current_time, group_end)
        if math.isclose(current_time % beats_per_measure_quarter, 0.0, abs_tol=1e-6):
            measure_no += 1
            if event_index < len(events_sorted):
                measure = _ensure_measure(part, measure_no)

    tree = ET.ElementTree(root)
    ET.indent(tree, space="  ")
    tree.write(out_path, encoding="utf-8", xml_declaration=True)


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(
        description="Extract PDF text and convert simple TAB/note tokens into MusicXML with tempo/divisions/duration."
    )
    parser.add_argument("pdf", type=Path, help="Input PDF path")
    parser.add_argument("-o", "--output", type=Path, default=Path("output.musicxml"), help="Output MusicXML path")
    parser.add_argument("--title", type=str, default="Extracted Score", help="MusicXML title")
    parser.add_argument("--tempo", type=int, default=120, help="Fallback tempo BPM")
    parser.add_argument("--divisions", type=int, default=480, help="MusicXML divisions (quarter-note resolution)")
    parser.add_argument(
        "--mode",
        choices=["auto", "tab", "tokens"],
        default="auto",
        help="Parsing mode: auto picks tab first, then note tokens.",
    )
    parser.add_argument(
        "--column-step",
        type=float,
        default=0.25,
        help="TAB 1 column length in quarter notes (default 0.25 = sixteenth).",
    )
    parser.add_argument(
        "--default-duration",
        type=float,
        default=0.25,
        help="Default duration in quarter notes when parsing note tokens.",
    )
    parser.add_argument(
        "--save-text",
        type=Path,
        default=None,
        help="Optional path to save extracted PDF text.",
    )
    return parser.parse_args()


def main() -> int:
    args = parse_args()
    if not args.pdf.exists():
        print(f"PDF not found: {args.pdf}")
        return 1

    text = extract_pdf_text(args.pdf)
    if args.save_text is not None:
        args.save_text.write_text(text, encoding="utf-8")

    tempo = detect_tempo(text, args.tempo)

    events: List[ParsedEvent] = []
    if args.mode in ("auto", "tab"):
        events = parse_events_from_tab(
            text=text,
            column_step_quarter=args.column_step,
            note_duration_quarter=args.column_step,
        )

    if (not events) and args.mode in ("auto", "tokens"):
        events = parse_events_from_note_tokens(
            text=text,
            default_duration_quarter=args.default_duration,
        )

    if not events:
        print("No note events parsed from PDF text.")
        print("Hint: check extracted text with --save-text and adjust mode/column-step/default-duration.")
        return 2

    events_to_musicxml(
        events=events,
        out_path=args.output,
        title=args.title,
        tempo_bpm=tempo,
        divisions=args.divisions,
    )

    print(f"Input PDF: {args.pdf}")
    print(f"Parsed events: {len(events)}")
    print(f"Tempo BPM: {tempo}")
    print(f"Divisions: {args.divisions}")
    print(f"Output MusicXML: {args.output}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
