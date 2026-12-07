# Velora - tools/read-qr.py: reads a QR code from a picture the way a phone camera does (OpenCV's QR detector, already
# installed on this PC). Used by tools/virtual-phone.mjs to "scan" the laptop screen. Prints the text, or exits 1.
import sys, cv2
img = cv2.imread(sys.argv[1])
if img is None:
    sys.exit("cannot read " + sys.argv[1])
text, points, _ = cv2.QRCodeDetector().detectAndDecode(img)
if not text:
    sys.exit("no QR code found")
print(text)
