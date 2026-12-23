#!/usr/bin/env python3
"""Generate docs/PromptShield_Project_Documentation.pdf from Markdown.

Requirements: Python 3.11+, reportlab, Pillow, and Windows Arial fonts in
C:\\Windows\\Fonts (arial.ttf, arialbd.ttf, ariali.ttf, arialbi.ttf).

Run from the repository root (promptshield-system/):
    python tools/generate_project_docs.py
"""

from __future__ import annotations

import re
import sys
import tempfile
import textwrap
from pathlib import Path
from xml.sax.saxutils import escape

from reportlab.lib import colors
from reportlab.lib.enums import TA_CENTER, TA_LEFT
from reportlab.lib.pagesizes import A4
from reportlab.lib.styles import ParagraphStyle
from reportlab.lib.utils import ImageReader
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont
from reportlab.pdfgen import canvas
from reportlab.platypus import (
    BaseDocTemplate,
    CondPageBreak,
    Frame,
    HRFlowable,
    Image as RLImage,
    KeepTogether,
    PageBreak,
    PageTemplate,
    Paragraph,
    Spacer,
    Table,
    TableStyle,
    XPreformatted,
)
from reportlab.platypus.tableofcontents import TableOfContents

ROOT = Path(__file__).resolve().parent.parent
SOURCE = ROOT / "docs" / "PROJECT_DOCUMENTATION.md"
OUTPUT = ROOT / "docs" / "PromptShield_Project_Documentation.pdf"
SCREENSHOT_DIR = ROOT / "docs"

PAGE_WIDTH, PAGE_HEIGHT = A4
MARGIN = 72.0  # 1 inch
CONTENT_WIDTH = PAGE_WIDTH - 2 * MARGIN
CONTENT_HEIGHT = PAGE_HEIGHT - 2 * MARGIN

INK = colors.HexColor("#1B1F23")
DARK_TEXT = colors.HexColor("#202124")
MUTED = colors.HexColor("#5F6368")
ACCENT = colors.HexColor("#2F5D50")
ACCENT_LIGHT = colors.HexColor("#4F6F52")
RULE = colors.HexColor("#D6D1C4")
GRID = colors.HexColor("#D8D3C7")
PAPER = colors.HexColor("#F7F5EF")
CODE_BG = colors.HexColor("#F3F0E7")
CODE_BORDER = colors.HexColor("#C9C3B5")

FONT_DIR = Path(r"C:\Windows\Fonts")
FONT_FILES = {
    "Arial": "arial.ttf",
    "Arial-Bold": "arialbd.ttf",
    "Arial-Italic": "ariali.ttf",
    "Arial-BoldItalic": "arialbi.ttf",
}


def register_fonts() -> None:
    missing = [name for name in FONT_FILES.values() if not (FONT_DIR / name).is_file()]
    if missing:
        raise SystemExit(
            "Missing Arial font files in C:\\Windows\\Fonts: " + ", ".join(missing)
        )
    for name, filename in FONT_FILES.items():
        pdfmetrics.registerFont(TTFont(name, str(FONT_DIR / filename)))
    pdfmetrics.registerFontFamily(
        "Arial",
        normal="Arial",
        bold="Arial-Bold",
        italic="Arial-Italic",
        boldItalic="Arial-BoldItalic",
    )


def make_styles() -> dict[str, ParagraphStyle]:
    base = ParagraphStyle(
        "Body",
        fontName="Arial",
        fontSize=11,
        leading=13.2,  # single spacing for 11 pt Arial
        alignment=TA_LEFT,
        textColor=DARK_TEXT,
        spaceBefore=0,
        spaceAfter=6,
        # Keep wrapped text strictly inside the 1-inch right margin even when
        # ReportLab measures inline Courier spans slightly differently.
        rightIndent=4,
    )
    return {
        "Body": base,
        "TableCaption": ParagraphStyle(
            "TableCaption",
            parent=base,
            fontName="Arial-Bold",
            keepWithNext=True,
            spaceBefore=8,
            spaceAfter=4,
        ),
        "BulletBody": ParagraphStyle(
            "BulletBody",
            parent=base,
            leftIndent=18,
            bulletIndent=4,
            bulletFontName="Arial",
            bulletFontSize=11,
            spaceAfter=3,
        ),
        "OrderedBody": ParagraphStyle(
            "OrderedBody",
            parent=base,
            leftIndent=22,
            bulletIndent=2,
            bulletFontName="Arial",
            bulletFontSize=11,
            spaceAfter=3,
        ),
        "BlockQuote": ParagraphStyle(
            "BlockQuote",
            parent=base,
            leftIndent=16,
            rightIndent=12,
            spaceBefore=3,
            spaceAfter=8,
            backColor=PAPER,
            borderColor=RULE,
            borderWidth=0.6,
            borderPadding=7,
        ),
        "SectionHeading2": ParagraphStyle(
            "SectionHeading2",
            fontName="Arial-Bold",
            fontSize=17,
            leading=21,
            textColor=INK,
            spaceBefore=0,
            spaceAfter=11,
            keepWithNext=True,
            rightIndent=4,
        ),
        "SectionHeading3": ParagraphStyle(
            "SectionHeading3",
            fontName="Arial-Bold",
            fontSize=13,
            leading=16,
            textColor=ACCENT,
            spaceBefore=12,
            spaceAfter=4,
            keepWithNext=True,
            rightIndent=4,
        ),
        "SectionHeading4": ParagraphStyle(
            "SectionHeading4",
            fontName="Arial-Bold",
            fontSize=11.5,
            leading=14.5,
            textColor=INK,
            spaceBefore=10,
            spaceAfter=3,
            keepWithNext=True,
            rightIndent=4,
        ),
        "TOCHeading": ParagraphStyle(
            "TOCHeading",
            fontName="Arial-Bold",
            fontSize=17,
            leading=21,
            textColor=INK,
            spaceBefore=0,
            spaceAfter=14,
        ),
        "TOC0": ParagraphStyle(
            "TOC0",
            fontName="Arial-Bold",
            fontSize=10.5,
            leading=14,
            textColor=INK,
            spaceBefore=3,
        ),
        "TOC1": ParagraphStyle(
            "TOC1",
            fontName="Arial",
            fontSize=9.8,
            leading=12.0,
            textColor=DARK_TEXT,
            leftIndent=16,
        ),
        "Caption": ParagraphStyle(
            "Caption",
            fontName="Arial-Italic",
            fontSize=9.5,
            leading=11.5,
            alignment=TA_CENTER,
            textColor=MUTED,
            spaceBefore=2,
            spaceAfter=10,
        ),
        "TableCell": ParagraphStyle(
            "TableCell",
            fontName="Arial",
            fontSize=8.6,
            leading=10.3,
            textColor=DARK_TEXT,
        ),
        "TableHeaderCell": ParagraphStyle(
            "TableHeaderCell",
            fontName="Arial-Bold",
            fontSize=8.6,
            leading=10.3,
            textColor=colors.white,
        ),
        "CoverTitle": ParagraphStyle(
            "CoverTitle",
            fontName="Arial-Bold",
            fontSize=26,
            leading=32,
            textColor=INK,
        ),
        "CoverSubtitle": ParagraphStyle(
            "CoverSubtitle",
            fontName="Arial-Bold",
            fontSize=15,
            leading=19.5,
            textColor=ACCENT,
        ),
        "CoverCourse": ParagraphStyle(
            "CoverCourse",
            fontName="Arial",
            fontSize=11.5,
            leading=15,
            textColor=MUTED,
        ),
        "CoverNote": ParagraphStyle(
            "CoverNote",
            fontName="Arial",
            fontSize=9.5,
            leading=12.5,
            textColor=MUTED,
        ),
        "CoverTableCell": ParagraphStyle(
            "CoverTableCell",
            fontName="Arial",
            fontSize=9.5,
            leading=12.2,
            textColor=DARK_TEXT,
        ),
        "CoverTableHeader": ParagraphStyle(
            "CoverTableHeader",
            fontName="Arial-Bold",
            fontSize=9.5,
            leading=12.2,
            textColor=colors.white,
        ),
        "CodeBlock": ParagraphStyle(
            "CodeBlock",
            fontName="Courier",
            fontSize=8.0,
            leading=10.0,
            textColor=colors.HexColor("#24292F"),
        ),
    }


CODE_SPAN = re.compile(r"`([^`\n]+)`")
LINK_PATTERN = re.compile(r"\[([^\]]+)\]\(([^)]+)\)")
BOLD_PATTERN = re.compile(r"\*\*(.+?)\*\*")
ITALIC_PATTERN = re.compile(r"(?<!\*)\*(?!\*)([^*\n]+?)(?<!\*)\*(?!\*)")


SEPARATOR_ORDER = ("/", ".", "_", "-")


def _split_camel_case(atom: str) -> list[str]:
    """Split an identifier at CamelCase boundaries (e.g. ITestRun -> I, Test, Run)."""
    if len(atom) <= 1:
        return [atom]
    pieces: list[str] = []
    start = 0
    for index in range(1, len(atom)):
        prev_ch = atom[index - 1]
        ch = atom[index]
        next_ch = atom[index + 1] if index + 1 < len(atom) else ""
        if ch.isupper() and (prev_ch.islower() or prev_ch.isdigit()):
            pieces.append(atom[start:index])
            start = index
        elif ch.isupper() and prev_ch.isupper() and next_ch.islower():
            pieces.append(atom[start:index])
            start = index
    pieces.append(atom[start:])
    return [piece for piece in pieces if piece]


def _pack_pieces(pieces: list[str], max_chars: int) -> list[str]:
    lines: list[str] = []
    current = ""
    for piece in pieces:
        if len(piece) > max_chars:
            if current:
                lines.append(current)
                current = ""
            for start in range(0, len(piece), max_chars):
                chunk = piece[start : start + max_chars]
                if start + max_chars < len(piece):
                    lines.append(chunk)
                else:
                    current = chunk
            continue
        if current and len(current) + len(piece) > max_chars:
            lines.append(current)
            current = piece
        else:
            current += piece
    if current:
        lines.append(current)
    return lines or [""]


def split_code_for_width(
    code: str, max_chars: int, sep_index: int = 0
) -> list[str]:
    """Break a long code token into readable lines that fit a column width."""
    if max_chars < 1 or len(code) <= max_chars:
        return [code]
    if sep_index < len(SEPARATOR_ORDER):
        sep = SEPARATOR_ORDER[sep_index]
        if sep in code:
            escaped = re.escape(sep)
            parts = re.findall(f"[^{escaped}]*{escaped}|[^{escaped}]+", code)
            if len(parts) > 1:
                pieces: list[str] = []
                for part in parts:
                    if not part:
                        continue
                    if len(part) > max_chars:
                        pieces.extend(split_code_for_width(part, max_chars, sep_index + 1))
                    else:
                        pieces.append(part)
                return _pack_pieces(pieces, max_chars)
        return split_code_for_width(code, max_chars, sep_index + 1)
    return _pack_pieces(_split_camel_case(code), max_chars)


def inline_markup(
    text: str,
    code_size: float = 9.4,
    break_long_code: bool = False,
    code_max_chars: int | None = None,
) -> str:
    """Convert a small Markdown inline subset to ReportLab XML markup.

    When break_long_code is set (table cells), long unspaced inline code tokens
    are broken at path/filename/CamelCase boundaries so they fit the column
    instead of being split mid-word by ReportLab.
    """
    text = text.replace("\u00a0", " ").strip()
    code_spans: list[str] = []

    def save_code(match: re.Match[str]) -> str:
        token = f"ZZCODE{len(code_spans)}ZZ"
        code_spans.append(match.group(1))
        return token

    work = CODE_SPAN.sub(save_code, text)
    work = escape(work)

    def link_repl(match: re.Match[str]) -> str:
        label, url = match.group(1), match.group(2)
        return f'<link href="{url}" color="#2F5D50">{label}</link>'

    work = LINK_PATTERN.sub(link_repl, work)
    work = BOLD_PATTERN.sub(r"<b>\1</b>", work)
    work = ITALIC_PATTERN.sub(r"<i>\1</i>", work)

    for index, code in enumerate(code_spans):
        token = f"ZZCODE{index}ZZ"
        if break_long_code and code_max_chars and " " not in code:
            parts = split_code_for_width(code, code_max_chars)
        else:
            parts = [code]
        code_markup = "<br/>".join(escape(part) for part in parts)
        replacement = (
            f'<font name="Courier" size="{code_size}">{code_markup}</font>'
        )
        work = work.replace(token, replacement)
    return work


def split_table_row(line: str) -> list[str]:
    row = line.strip()
    if row.startswith("|"):
        row = row[1:]
    if row.endswith("|"):
        row = row[:-1]
    return [cell.strip() for cell in row.split("|")]


def is_table_separator(line: str) -> bool:
    stripped = line.strip()
    if not stripped.startswith("|"):
        return False
    cells = split_table_row(stripped)
    return bool(cells) and all(re.fullmatch(r":?-{2,}:?", cell) for cell in cells)


def plain_text(markdown: str) -> str:
    text = CODE_SPAN.sub(lambda m: m.group(1), markdown)
    text = text.replace("**", "").replace("`", "")
    return text


def longest_word_width(texts: list[str], header: str) -> float:
    def words(value: str) -> list[str]:
        return [w for w in re.split(r"[\s/]+", plain_text(value)) if w]

    widths = [0.0]
    for word in words(header):
        widths.append(pdfmetrics.stringWidth(word, "Arial-Bold", 8.6))
    for value in texts:
        for word in words(value):
            widths.append(pdfmetrics.stringWidth(word, "Arial", 8.6))
    return max(widths)


def compute_column_widths(headers: list[str], rows: list[list[str]]) -> list[float]:
    column_count = len(headers)
    mins: list[float] = []
    weights: list[float] = []
    for col in range(column_count):
        values = [row[col] if col < len(row) else "" for row in rows]
        texts = [plain_text(v) for v in values]
        avg_len = sum(len(t) for t in texts) / max(1, len(texts))
        max_len = max((len(t) for t in texts), default=0)
        header_plain = plain_text(headers[col])
        # Avoid a tiny ID column but keep long prose columns proportional.
        weight = max(4.0, 0.65 * avg_len + 0.25 * max_len + 0.35 * len(header_plain) + 3.0)
        min_width = longest_word_width(values, headers[col]) + 11.0
        min_width = max(min_width, 26.0)
        # Keep normal identifiers and status phrases intact; only very long
        # path/code tokens are allowed to break at separators (see above).
        min_width = min(min_width, 105.0)
        mins.append(min_width)
        weights.append(weight)

    if sum(mins) > CONTENT_WIDTH:
        scale = CONTENT_WIDTH / sum(mins)
        mins = [m * scale for m in mins]

    widths = [0.0] * column_count
    free = [True] * column_count
    remaining = CONTENT_WIDTH
    while True:
        free_indices = [i for i, is_free in enumerate(free) if is_free]
        if not free_indices:
            break
        weight_sum = sum(weights[i] for i in free_indices)
        changed = False
        for i in free_indices:
            proposed = remaining * weights[i] / weight_sum if weight_sum else remaining / len(free_indices)
            widths[i] = proposed
        for i in free_indices:
            if widths[i] < mins[i] - 0.01:
                widths[i] = mins[i]
                free[i] = False
                remaining -= mins[i]
                changed = True
                break
        if not changed:
            break
    if abs(sum(widths) - CONTENT_WIDTH) > 0.5:
        delta = CONTENT_WIDTH - sum(widths)
        widest = max(range(column_count), key=lambda i: widths[i])
        widths[widest] += delta
    return widths


def column_code_chars(width: float, code_size: float = 7.6) -> int:
    """Characters of Courier code that fit in a column cell with padding."""
    char_width = pdfmetrics.stringWidth("M", "Courier", code_size)
    return max(6, int((width - 11.5) / char_width))


def build_table(headers: list[str], rows: list[list[str]], styles: dict[str, ParagraphStyle]) -> Table:
    widths = compute_column_widths(headers, rows)
    # Code spans in tables are rendered at 7.6 pt Courier; give each column a
    # width-aware character budget for clean breaks at separators/CamelCase.
    code_budgets = [column_code_chars(width, 7.6) for width in widths]
    data = [
        [
            Paragraph(
                inline_markup(
                    cell,
                    code_size=7.6,
                    break_long_code=True,
                    code_max_chars=code_budgets[column_index],
                ),
                styles["TableHeaderCell"],
            )
            for column_index, cell in enumerate(headers)
        ]
    ]
    for row in rows:
        padded = row + [""] * (len(headers) - len(row))
        data.append(
            [
                Paragraph(
                    inline_markup(
                        cell,
                        code_size=7.6,
                        break_long_code=True,
                        code_max_chars=code_budgets[column_index],
                    ),
                    styles["TableCell"],
                )
                for column_index, cell in enumerate(padded[: len(headers)])
            ]
        )
    table = Table(data, colWidths=widths, repeatRows=1, hAlign="LEFT")
    table.setStyle(
        TableStyle(
            [
                ("BACKGROUND", (0, 0), (-1, 0), INK),
                ("TEXTCOLOR", (0, 0), (-1, 0), colors.white),
                ("VALIGN", (0, 0), (-1, -1), "TOP"),
                ("LEFTPADDING", (0, 0), (-1, -1), 4.5),
                ("RIGHTPADDING", (0, 0), (-1, -1), 4.5),
                ("TOPPADDING", (0, 0), (-1, -1), 3.2),
                ("BOTTOMPADDING", (0, 0), (-1, -1), 3.8),
                ("GRID", (0, 0), (-1, -1), 0.4, GRID),
                ("LINEBELOW", (0, 0), (-1, 0), 0.8, INK),
                ("ROWBACKGROUNDS", (0, 1), (-1, -1), [colors.white, PAPER]),
            ]
        )
    )
    return table


def wrap_code_lines(code: str, max_chars: int = 88) -> str:
    wrapped: list[str] = []
    for raw_line in code.replace("\t", "    ").split("\n"):
        if len(raw_line) <= max_chars:
            wrapped.append(raw_line)
            continue
        stripped = raw_line.lstrip(" ")
        indent_count = len(raw_line) - len(stripped)
        prefix = " " * min(indent_count, 12)
        pieces = textwrap.wrap(
            raw_line,
            width=max_chars,
            subsequent_indent=prefix + "    ",
            break_long_words=True,
            break_on_hyphens=False,
            replace_whitespace=False,
            drop_whitespace=True,
        )
        wrapped.extend(pieces or [""])
    return "\n".join(wrapped)


def build_code_block(code: str, styles: dict[str, ParagraphStyle]) -> Table:
    wrapped = wrap_code_lines(code)
    content = XPreformatted(escape(wrapped), styles["CodeBlock"])
    block = Table([[content]], colWidths=[CONTENT_WIDTH], hAlign="LEFT")
    block.setStyle(
        TableStyle(
            [
                ("BACKGROUND", (0, 0), (-1, -1), CODE_BG),
                ("LINEBEFORE", (0, 0), (0, -1), 2.6, ACCENT),
                ("BOX", (0, 0), (-1, -1), 0.4, CODE_BORDER),
                ("LEFTPADDING", (0, 0), (-1, -1), 9),
                ("RIGHTPADDING", (0, 0), (-1, -1), 7),
                ("TOPPADDING", (0, 0), (-1, -1), 6),
                ("BOTTOMPADDING", (0, 0), (-1, -1), 6.5),
            ]
        )
    )
    return block


def build_image(path: Path, caption: str, styles: dict[str, ParagraphStyle]) -> KeepTogether:
    if not path.is_file():
        raise SystemExit(f"Image referenced by documentation was not found: {path}")
    reader = ImageReader(str(path))
    width_px, height_px = reader.getSize()
    max_height = 430.0
    scale = min(CONTENT_WIDTH / width_px, max_height / height_px)
    image = RLImage(str(path), width=width_px * scale, height=height_px * scale)
    image.hAlign = "CENTER"
    caption_flow = Paragraph(inline_markup(caption), styles["Caption"])
    return KeepTogether([Spacer(1, 4), image, Spacer(1, 2), caption_flow])


def is_block_start(lines: list[str], index: int) -> bool:
    line = lines[index]
    stripped = line.strip()
    if not stripped:
        return True
    if stripped.startswith("<!--") or stripped.startswith("```"):
        return True
    if re.match(r"^#{2,4}\s+", line):
        return True
    if stripped.startswith("|") and index + 1 < len(lines) and is_table_separator(lines[index + 1]):
        return True
    if stripped in ("---", "***", "___"):
        return True
    if stripped.startswith(">"):
        return True
    if re.match(r"^-\s+", line):
        return True
    if re.match(r"^\d+\.\s+", line):
        return True
    if re.fullmatch(r"!\[([^\]]*)\]\(([^)]+)\)", stripped):
        return True
    return False


def parse_front_matter(front_lines: list[str]) -> tuple[str, list[str], list[list[str]]]:
    title = "PromptShield PSTS — Project Documentation"
    subtitles: list[str] = []
    meta_rows: list[list[str]] = []
    for raw in front_lines:
        stripped = raw.strip()
        if not stripped or stripped.startswith("<!--"):
            continue
        if stripped.startswith("# ") and title == "PromptShield PSTS — Project Documentation":
            title = stripped[2:].strip()
        elif stripped.startswith("|"):
            if is_table_separator(stripped):
                continue
            cells = split_table_row(stripped)
            if len(cells) >= 2:
                meta_rows.append(cells[:2])
        elif stripped.startswith("**") and stripped.endswith("**") and len(stripped) > 4:
            subtitles.append(stripped[2:-2].strip())
        else:
            subtitles.append(stripped)
    return title, subtitles, meta_rows


def build_cover(
    title: str,
    subtitles: list[str],
    meta_rows: list[list[str]],
    styles: dict[str, ParagraphStyle],
) -> list[object]:
    story: list[object] = [Spacer(1, 34)]
    story.append(Paragraph(escape(title), styles["CoverTitle"]))
    story.append(Spacer(1, 10))
    story.append(
        HRFlowable(
            width=92,
            thickness=4,
            color=ACCENT_LIGHT,
            spaceBefore=0,
            spaceAfter=16,
            hAlign="LEFT",
        )
    )
    for index, subtitle in enumerate(subtitles):
        style = styles["CoverSubtitle"] if index == 0 else styles["CoverCourse"]
        story.append(Paragraph(inline_markup(subtitle), style))
        story.append(Spacer(1, 6 if index == 0 else 4))
    story.append(Spacer(1, 30))

    if meta_rows:
        header = meta_rows[0]
        body_rows = meta_rows[1:] if len(meta_rows) > 1 else []
        if header and plain_text(header[0]).lower() == "document field" and len(header) >= 2:
            pass
        else:
            header = ["Document field", "Value"]
            body_rows = meta_rows
        label_style = ParagraphStyle(
            "CoverLabel",
            parent=styles["CoverTableCell"],
            fontName="Arial-Bold",
        )
        data = [
            [
                Paragraph(inline_markup(header[0], code_size=8.4), styles["CoverTableHeader"]),
                Paragraph(inline_markup(header[1], code_size=8.4), styles["CoverTableHeader"]),
            ]
        ]
        for row in body_rows:
            data.append(
                [
                    Paragraph(inline_markup(row[0], code_size=8.4), label_style),
                    Paragraph(inline_markup(row[1], code_size=8.4), styles["CoverTableCell"]),
                ]
            )
        meta_table = Table(
            data,
            colWidths=[132.0, CONTENT_WIDTH - 132.0],
            repeatRows=1,
            hAlign="LEFT",
        )
        meta_table.setStyle(
            TableStyle(
                [
                    ("BACKGROUND", (0, 0), (-1, 0), INK),
                    ("TEXTCOLOR", (0, 0), (-1, 0), colors.white),
                    ("VALIGN", (0, 0), (-1, -1), "TOP"),
                    ("LEFTPADDING", (0, 0), (-1, -1), 7),
                    ("RIGHTPADDING", (0, 0), (-1, -1), 7),
                    ("TOPPADDING", (0, 0), (-1, -1), 4.6),
                    ("BOTTOMPADDING", (0, 0), (-1, -1), 5.0),
                    ("GRID", (0, 0), (-1, -1), 0.4, GRID),
                    ("LINEBELOW", (0, 0), (-1, 0), 0.8, INK),
                    ("ROWBACKGROUNDS", (0, 1), (-1, -1), [colors.white, PAPER]),
                ]
            )
        )
        story.append(meta_table)

    story.append(Spacer(1, 26))
    story.append(
        Paragraph(
            "Prepared for the COMP 019 Final Project submission. This document describes the live / Ollama "
            "edition (SQL Server + NUnit). Replace all bracketed placeholders before submitting.",
            styles["CoverNote"],
        )
    )
    return story


class PromptShieldDocTemplate(BaseDocTemplate):
    def __init__(self, filename: str, total_pages: int | None = None, **kwargs):
        BaseDocTemplate.__init__(self, filename, **kwargs)
        self.total_pages = total_pages
        frame = Frame(
            self.leftMargin,
            self.bottomMargin,
            self.width,
            self.height,
            id="normal",
            leftPadding=0,
            rightPadding=0,
            topPadding=0,
            bottomPadding=0,
        )
        self.addPageTemplates([PageTemplate(id="main", frames=[frame], onPage=self._draw_header_footer)])

    def _draw_header_footer(self, canv: canvas.Canvas, doc: BaseDocTemplate) -> None:
        if doc.page == 1:
            return
        canv.saveState()
        canv.setFont("Arial", 8.2)
        canv.setFillColor(MUTED)
        canv.drawString(MARGIN, PAGE_HEIGHT - 45, "PromptShield PSTS — Project Documentation")
        canv.drawRightString(PAGE_WIDTH - MARGIN, PAGE_HEIGHT - 45, "COMP 019 Final Project")
        canv.setStrokeColor(RULE)
        canv.setLineWidth(0.5)
        canv.line(MARGIN, PAGE_HEIGHT - 52, PAGE_WIDTH - MARGIN, PAGE_HEIGHT - 52)
        canv.line(MARGIN, 52, PAGE_WIDTH - MARGIN, 52)
        canv.drawString(MARGIN, 38.5, "Live / Ollama edition — SQL Server + NUnit")
        if self.total_pages:
            canv.drawRightString(
                PAGE_WIDTH - MARGIN, 38.5, f"Page {doc.page} of {self.total_pages}"
            )
        canv.restoreState()

    def afterFlowable(self, flowable) -> None:
        style_name = getattr(getattr(flowable, "style", None), "name", "")
        levels = {"SectionHeading2": 0, "SectionHeading3": 1, "SectionHeading4": 2}
        if style_name in levels:
            level = levels[style_name]
            text = flowable.getPlainText()
            key = f"heading-{id(flowable)}"
            self.canv.bookmarkPage(key)
            self.canv.addOutlineEntry(text, key, level=level, closed=False)
            if level <= 1:
                self.notify("TOCEntry", (level, text, self.page, key))


def build_story(
    source_lines: list[str],
    styles: dict[str, ParagraphStyle],
) -> tuple[list[object], str]:
    # Split front matter and body.
    body_start = 0
    while body_start < len(source_lines) and not source_lines[body_start].startswith("## "):
        body_start += 1
    front_lines = source_lines[:body_start]
    body_lines = source_lines[body_start:]
    title, subtitles, meta_rows = parse_front_matter(front_lines)

    story: list[object] = []
    story.extend(build_cover(title, subtitles, meta_rows, styles))
    story.append(PageBreak())

    toc = TableOfContents()
    toc.levelStyles = [styles["TOC0"], styles["TOC1"]]
    toc.dotsMinLevel = 0
    story.append(Paragraph("Contents", styles["TOCHeading"]))
    story.append(toc)
    story.append(PageBreak())

    i = 0
    n = len(body_lines)
    while i < n:
        line = body_lines[i]
        stripped = line.strip()
        if not stripped:
            i += 1
            continue
        if stripped == "<!-- pagebreak -->":
            if story and not isinstance(story[-1], PageBreak):
                story.append(PageBreak())
            i += 1
            continue
        if stripped.startswith("<!--"):
            i += 1
            continue
        if stripped.startswith("```"):
            i += 1
            code_lines: list[str] = []
            while i < n and not body_lines[i].strip().startswith("```"):
                code_lines.append(body_lines[i])
                i += 1
            if i < n:
                i += 1
            story.append(Spacer(1, 2))
            story.append(KeepTogether([build_code_block("\n".join(code_lines), styles)]))
            story.append(Spacer(1, 7))
            continue
        image_match = re.fullmatch(r"!\[([^\]]*)\]\(([^)]+)\)", stripped)
        if image_match:
            caption = image_match.group(1)
            rel_path = image_match.group(2)
            image_path = (ROOT / rel_path).resolve()
            story.append(build_image(image_path, caption, styles))
            i += 1
            continue
        if line.startswith("#### "):
            text = line[5:].strip()
            story.append(Paragraph(inline_markup(text), styles["SectionHeading4"]))
            i += 1
            continue
        if line.startswith("### "):
            text = line[4:].strip()
            story.append(Paragraph(inline_markup(text), styles["SectionHeading3"]))
            i += 1
            continue
        if line.startswith("## "):
            text = line[3:].strip()
            # Do not strand a major section heading/footer rule at the very
            # bottom of a page; start it on the next page with its content.
            story.append(CondPageBreak(190))
            story.append(Paragraph(inline_markup(text), styles["SectionHeading2"]))
            story.append(
                HRFlowable(
                    width="100%",
                    thickness=0.9,
                    color=ACCENT_LIGHT,
                    spaceBefore=0,
                    spaceAfter=9,
                )
            )
            i += 1
            continue
        if stripped.startswith("|") and i + 1 < n and is_table_separator(body_lines[i + 1]):
            headers = split_table_row(body_lines[i])
            i += 2
            rows: list[list[str]] = []
            while i < n and body_lines[i].strip().startswith("|"):
                rows.append(split_table_row(body_lines[i]))
                i += 1
            story.append(Spacer(1, 1))
            story.append(build_table(headers, rows, styles))
            story.append(Spacer(1, 9))
            continue
        if stripped in ("---", "***", "___"):
            story.append(
                HRFlowable(
                    width="100%",
                    thickness=0.5,
                    color=RULE,
                    spaceBefore=4,
                    spaceAfter=7,
                )
            )
            i += 1
            continue
        if stripped.startswith(">"):
            quote_lines: list[str] = []
            while i < n and body_lines[i].strip().startswith(">"):
                quote_text = re.sub(r"^\s*>\s?", "", body_lines[i]).strip()
                if quote_text:
                    quote_lines.append(quote_text)
                i += 1
            quote = " ".join(quote_lines)
            story.append(Paragraph(inline_markup(quote), styles["BlockQuote"]))
            continue
        bullet_match = re.match(r"^-\s+(.*)$", line)
        if bullet_match:
            parts = [bullet_match.group(1).strip()]
            i += 1
            while i < n and not is_block_start(body_lines, i):
                parts.append(body_lines[i].strip())
                i += 1
            text = " ".join(part for part in parts if part)
            story.append(
                Paragraph(inline_markup(text), styles["BulletBody"], bulletText="•")
            )
            continue
        ordered_match = re.match(r"^(\d+)\.\s+(.*)$", line)
        if ordered_match:
            number = int(ordered_match.group(1))
            parts = [ordered_match.group(2).strip()]
            i += 1
            while i < n and not is_block_start(body_lines, i):
                parts.append(body_lines[i].strip())
                i += 1
            text = " ".join(part for part in parts if part)
            story.append(
                Paragraph(inline_markup(text), styles["OrderedBody"], bulletText=f"{number}.")
            )
            continue

        # Plain paragraph; join soft-wrapped Markdown lines.
        parts = [stripped]
        i += 1
        while i < n and not is_block_start(body_lines, i):
            parts.append(body_lines[i].strip())
            i += 1
        text = " ".join(parts)
        style = styles["TableCaption"] if re.match(r"^\*\*Table\s", text) else styles["Body"]
        story.append(Paragraph(inline_markup(text), style))

    return story, title


def build_pdf(
    output_path: Path,
    lines: list[str],
    styles: dict[str, ParagraphStyle],
    total_pages: int | None,
) -> tuple[int, str]:
    story, title = build_story(lines, styles)
    doc = PromptShieldDocTemplate(
        str(output_path),
        total_pages=total_pages,
        pagesize=A4,
        leftMargin=MARGIN,
        rightMargin=MARGIN,
        topMargin=MARGIN,
        bottomMargin=MARGIN,
        title=title,
        author="PromptShield Project Team",
        subject="COMP 019 Final Project — PromptShield PSTS Project Documentation",
        creator="tools/generate_project_docs.py (ReportLab)",
    )
    doc.multiBuild(story)
    return doc.page, title


def main() -> int:
    if not SOURCE.is_file():
        raise SystemExit(f"Documentation source not found: {SOURCE}")
    register_fonts()
    styles = make_styles()
    lines = SOURCE.read_text(encoding="utf-8").splitlines()

    # Pass 1 resolves the TOC and gives the final page count; pass 2 uses that
    # count for the "Page X of Y" footer. Both passes use the standard canvas so
    # PDF outline bookmarks and internal links resolve to the correct pages.
    with tempfile.TemporaryDirectory() as temp_dir:
        first_pass = Path(temp_dir) / "preview.pdf"
        total_pages, _ = build_pdf(first_pass, lines, styles, None)
    _, title = build_pdf(OUTPUT, lines, styles, total_pages)
    print(
        f"Generated {OUTPUT} ({OUTPUT.stat().st_size} bytes, {total_pages} pages) — {title}"
    )
    return 0


if __name__ == "__main__":
    sys.exit(main())
