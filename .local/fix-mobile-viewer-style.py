from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\apps\mobile\app\game\[id].tsx")
text = p.read_text(encoding="utf-8")
text = text.replace("""  viewer: {
    flex: 1,
    backgroundColor: 'rgba(2, 6, 23, 0.94)',""",
"""  viewer: {
    flex: 1,
    backgroundColor: 'rgba(2, 6, 23, 0.94)',""")
text = text.replace("""  viewerClose: {
    position: 'absolute',
    top: 48,
    right: 20,
    width: 40,
    height: 40,
    borderRadius: 20,
    alignItems: 'center',
    justifyContent: 'center',
    backgroundColor: 'rgba(255,255,255,0.16)',
  },""",
"""  viewerClose: {
    position: 'absolute',
    top: 48,
    right: 20,
    zIndex: 10,
    width: 40,
    height: 40,
    borderRadius: 20,
    alignItems: 'center',
    justifyContent: 'center',
    backgroundColor: 'rgba(15, 23, 42, 0.65)',
  },""")
text = text.replace("""  viewerNav: {
    position: 'absolute',
    top: '50%',
    marginTop: -32,
    width: 56,
    height: 74,
    borderRadius: radius.md,
    alignItems: 'center',
    justifyContent: 'center',
    backgroundColor: 'rgba(255,255,255,0.16)',
  },""",
"""  viewerNav: {
    position: 'absolute',
    top: '50%',
    marginTop: -32,
    zIndex: 10,
    width: 56,
    height: 74,
    borderRadius: radius.md,
    alignItems: 'center',
    justifyContent: 'center',
    backgroundColor: 'rgba(15, 23, 42, 0.65)',
  },""")
text = text.replace("""  viewerCounter: {
    position: 'absolute',
    bottom: 32,""",
"""  viewerCounter: {
    position: 'absolute',
    bottom: 32,
    zIndex: 10,""")
p.write_text(text, encoding="utf-8")
print("mobile viewer styles fixed")