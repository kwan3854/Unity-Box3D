cmake_minimum_required(VERSION 3.22)
project(box3d_unity VERSION 0.2.0 LANGUAGES C CXX)

set(BUILD_SHARED_LIBS OFF)
set(CMAKE_POSITION_INDEPENDENT_CODE ON)
set(CMAKE_C_VISIBILITY_PRESET hidden)
set(BOX3D_DOUBLE_PRECISION OFF CACHE BOOL "ABI v1 uses floats" FORCE)
add_subdirectory(box3d EXCLUDE_FROM_ALL)
find_package(Threads REQUIRED)

add_library(box3d_unity_bridge SHARED
    bridge/src/box3d_unity.c
    bridge/src/shapes.c
    bridge/src/queries.c
    bridge/src/joints.c
    bridge/src/contacts.c)
set_target_properties(box3d_unity_bridge PROPERTIES
    OUTPUT_NAME box3d_unity C_STANDARD 17 C_STANDARD_REQUIRED YES C_EXTENSIONS NO
    BUILD_WITH_INSTALL_NAME_DIR ON INSTALL_NAME_DIR "@rpath")
target_compile_definitions(box3d_unity_bridge PRIVATE B3U_BUILD)
target_include_directories(box3d_unity_bridge PUBLIC bridge/include)
target_link_libraries(box3d_unity_bridge PRIVATE box3d::box3d Threads::Threads)
if(MSVC)
    target_compile_options(box3d_unity_bridge PRIVATE /W4 /WX /fp:precise)
else()
    target_compile_options(box3d_unity_bridge PRIVATE -Wall -Wextra -Werror -ffp-contract=off)
endif()

include(CTest)
if(BUILD_TESTING)
    foreach(name IN ITEMS tests bench)
        add_executable(box3d_unity_${name} tests/${name}.cpp)
        target_compile_features(box3d_unity_${name} PRIVATE cxx_std_17)
        target_link_libraries(box3d_unity_${name} PRIVATE box3d_unity_bridge)
    endforeach()
    add_test(NAME box3d_unity_tests COMMAND box3d_unity_tests)

    add_executable(box3d_unity_expansion tests/expansion.c)
    set_target_properties(box3d_unity_expansion PROPERTIES C_STANDARD 17 C_STANDARD_REQUIRED YES C_EXTENSIONS NO)
    target_link_libraries(box3d_unity_expansion PRIVATE box3d_unity_bridge)
    if(NOT MSVC)
        target_link_libraries(box3d_unity_expansion PRIVATE m)
    endif()
    add_test(NAME box3d_unity_expansion COMMAND box3d_unity_expansion)
endif()
