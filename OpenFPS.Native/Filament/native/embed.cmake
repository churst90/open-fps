# Writes a binary file as a C++ array: ofg_surface_material and its size.
file(READ ${IN} HEX HEX)
string(LENGTH "${HEX}" LEN)
math(EXPR SIZE "${LEN} / 2")
string(REGEX REPLACE "([0-9a-f][0-9a-f])" "0x\\1," BYTES "${HEX}")
file(WRITE ${OUT} "extern \"C\" { extern const unsigned char ofg_surface_material[] = {${BYTES}};\nextern const unsigned long long ofg_surface_material_size = ${SIZE}ULL; }\n")
