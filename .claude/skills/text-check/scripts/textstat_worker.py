"""textstat numbers for tools.mjs: reads {"text": ...} as JSON on stdin, prints {"fkgl", "fre", "fog"}.

Run with -I (isolated mode) by the interpreter that has textstat: TEXTSTAT_PYTHON, or python3 / python
from PATH when it imports textstat. English only; tools.mjs does not call it for other languages.
"""
import json
import sys

import textstat


def main():
    text = json.loads(sys.stdin.buffer.read().decode("utf-8"))["text"]
    textstat.set_lang("en_US")
    out = dict(
        fkgl=round(textstat.flesch_kincaid_grade(text), 1),
        fre=round(textstat.flesch_reading_ease(text), 1),
        fog=round(textstat.gunning_fog(text), 1),
    )
    sys.stdout.write(json.dumps(out))


if __name__ == "__main__":
    main()
