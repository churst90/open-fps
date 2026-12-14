# The C face on Filament (openfps_filament.cpp) and its surface materials, built against a Filament release.
#   cmake -S . -B <build> -G Ninja -DFILAMENT_DIR=<release>/filament && cmake --build <build>
# tools/build-filament.sh does this and copies the library into lib/.
cmake_minimum_required(VERSION 3.20)
project(openfps_filament CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_POSITION_INDEPENDENT_CODE ON)
# Filament's Windows release links its lib/x86_64/mt archives against the static C runtime; ours must match.
set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded")
if(NOT FILAMENT_DIR)
  message(FATAL_ERROR "FILAMENT_DIR is the release's filament folder")
endif()

# The materials, each compiled by the release's own matc and turned into a C++ array named ofg_<name>_material. Each
# depends on wet.fs and sky.fs too, which the surfaces include, fire.fs, which the flames and the smoke do, and person.fs, which skin and cloth do.
set(MATERIAL_SOURCES)
foreach(NAME surface textured clear water paint rain marks flame smoke lamp field adapt aureole skin cloth)
  set(FILAMAT ${CMAKE_BINARY_DIR}/${NAME}.filamat)
  set(FILAMAT_CPP ${CMAKE_BINARY_DIR}/${NAME}_material.cpp)
  add_custom_command(
    OUTPUT ${FILAMAT}
    COMMAND ${FILAMENT_DIR}/bin/matc${CMAKE_EXECUTABLE_SUFFIX} -p desktop -a opengl -a vulkan -o ${FILAMAT} ${CMAKE_SOURCE_DIR}/${NAME}.mat
    DEPENDS ${CMAKE_SOURCE_DIR}/${NAME}.mat ${CMAKE_SOURCE_DIR}/wet.fs ${CMAKE_SOURCE_DIR}/sky.fs ${CMAKE_SOURCE_DIR}/fire.fs ${CMAKE_SOURCE_DIR}/person.fs)
  add_custom_command(
    OUTPUT ${FILAMAT_CPP}
    COMMAND ${CMAKE_COMMAND} -DIN=${FILAMAT} -DOUT=${FILAMAT_CPP} -DNAME=ofg_${NAME}_material -P ${CMAKE_SOURCE_DIR}/embed.cmake
    DEPENDS ${FILAMAT} ${CMAKE_SOURCE_DIR}/embed.cmake)
  list(APPEND MATERIAL_SOURCES ${FILAMAT_CPP})
endforeach()

add_library(openfps_filament SHARED openfps_filament.cpp ${MATERIAL_SOURCES})
target_include_directories(openfps_filament PRIVATE ${FILAMENT_DIR}/include)
if(WIN32)
  set(FILAMENT_LIBS ${FILAMENT_DIR}/lib/x86_64/mt)
else()
  set(FILAMENT_LIBS ${FILAMENT_DIR}/lib/x86_64)
endif()
target_link_directories(openfps_filament PRIVATE ${FILAMENT_LIBS})
# Only the ofg_ functions are exported; everything of Filament's stays inside.
if(WIN32)
  target_compile_definitions(openfps_filament PRIVATE "OFG_API=__declspec(dllexport)" NOMINMAX WIN32_LEAN_AND_MEAN)
  target_compile_options(openfps_filament PRIVATE /bigobj /utf-8)
else()
  set_target_properties(openfps_filament PROPERTIES CXX_VISIBILITY_PRESET hidden VISIBILITY_INLINES_HIDDEN ON)
  target_compile_definitions(openfps_filament PRIVATE "OFG_API=__attribute__((visibility(\"default\")))")
endif()
# The Windows release has no WebGPU backend (no webgpu_dawn.lib in v1.81.1); it draws with OpenGL or Vulkan.
if(WIN32)
  set(WEBGPU "")
else()
  set(WEBGPU webgpu_dawn)
endif()
# ktxreader and basis_transcoder read the packed texture sets (docs/GRAPHICS.md, stage 4).
target_link_libraries(openfps_filament PRIVATE
  ktxreader basis_transcoder filament-iblprefilter filament backend bluegl bluevk ${WEBGPU} filabridge filaflat geometry ibl-lite smol-v utils abseil zstd perfetto)
if(UNIX)
  # Filament's Linux release is built on LLVM's libc++; LIBCXX_DIR holds it as static archives
  # (tools/build-filament.sh), linked in whole so a player needs no libc++ of their own.
  if(NOT LIBCXX_DIR)
    message(FATAL_ERROR "LIBCXX_DIR is a static libc++ (tools/build-filament.sh builds one)")
  endif()
  target_compile_options(openfps_filament PRIVATE -nostdinc++ -isystem ${LIBCXX_DIR}/include/c++/v1)
  target_link_options(openfps_filament PRIVATE -nostdlib++ -static-libgcc -Wl,--no-undefined -Wl,--exclude-libs,ALL
    # BlueGL's assembly has no stack note, which would mark the library as wanting an executable stack; it
    # does not, and glibc refuses to load one that says so.
    -Wl,-z,noexecstack)
  target_link_libraries(openfps_filament PRIVATE ${LIBCXX_DIR}/lib/libc++.a ${LIBCXX_DIR}/lib/libc++abi.a X11 dl pthread m)
endif()
if(WIN32)
  # OpenGL and its window glue, as Filament's own Windows samples link them; Vulkan's loader BlueVK opens at run time.
  target_link_libraries(openfps_filament PRIVATE opengl32 gdi32 user32 shlwapi ws2_32)
endif()
